using System.Windows.Threading;
using AblageLotse.Core;

namespace AblageLotse.App;

/// <summary>
/// Ein verbundenes Archiv mit Bestand, Suchindex, Git-Stand, Zuordnungen und Favoriten.
/// Bestand, Index und Git werden unabhängig aktualisiert; alle Ereignisse kommen auf dem Oberflächen-Thread.
/// </summary>
internal sealed class ArchiveSession : IDisposable
{
    private readonly SettingsStore store;
    private readonly Func<bool> canRefresh;
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer refreshTimer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private readonly DispatcherTimer watchTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly SemaphoreSlim scanLock = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private readonly WatchedFolderMonitor watchMonitor = new();
    private readonly ArchiveMonitor monitor;
    private CancellationTokenSource? indexCancellation;
    private DateTime lastGitRefresh;
    private bool scanned, indexReady;

    public ArchiveRepository Repository { get; }
    public GitService Git { get; }
    public RuleEngine Rules { get; } = new();
    public ContentSearchIndex Search { get; } = new();
    public Favorites Favorites { get; }
    public WatchedFolders Watched { get; }
    /// <summary>Geschützter Bereich Zugänge/ mit dem Sitzungspasswort.</summary>
    public CredentialVault Credentials { get; }
    private readonly CredentialSession credentialSession;
    public UndoHistory Undo { get; } = new();
    public IReadOnlyList<ArchiveFile> Files { get; private set; } = [];
    public IReadOnlyList<string> Directories { get; private set; } = [];
    public string[] Areas { get; private set; } = [];
    public IReadOnlyList<WatchedFile> NewFiles { get; private set; } = [];
    public IEnumerable<string> Folders => Directories.Concat(Areas);
    public Task IndexTask { get; private set; } = Task.CompletedTask;
    public bool IsDisposed { get; private set; }

    public event Action? SnapshotChanged;
    public event Action<string>? IndexStatusChanged;
    public event Action? IndexReady;
    public event Action<string, string>? GitChanged;
    public event Action? NewFilesChanged;
    public event Action<string>? Failed;

    public ArchiveSession(string root, SettingsStore store, Func<bool> canRefresh, IUserPrompts prompts)
    {
        this.store = store; this.canRefresh = canRefresh;
        Repository = new(root); Git = new(Repository.Root);
        Rules.Load(store.RulesPath(Repository.Root));
        Favorites = new(store.FavoritesPath(Repository.Root));
        Watched = new(store.WatchedPath(Repository.Root), Repository.Root);
        credentialSession = new(prompts);
        Credentials = new(Repository.Root, store.CredentialStatePath(Repository.Root), credentialSession, path => WindowsRecycleBin.RecycleAsync(path));
        monitor = new(Repository.Root); monitor.Changed += (_, _) => Schedule(refreshTimer);
        watchMonitor.Changed += (_, _) => Schedule(watchTimer);
        refreshTimer.Tick += async (_, _) => { refreshTimer.Stop(); await RefreshAllAsync(); };
        watchTimer.Tick += async (_, _) => { watchTimer.Stop(); await RefreshWatchedAsync(); };
        watchMonitor.Follow(Watched.Folders);
    }

    public void SaveRules() => Rules.Save(store.RulesPath(Repository.Root));

    /// <summary>Ersetzt alle Zuordnungen; bei einem Speicherfehler bleibt der vorherige Stand aktiv.</summary>
    public void ReplaceRules(IEnumerable<SortRule> replacement)
    {
        var previous = Rules.Rules.ToArray(); var next = replacement.ToArray();
        Rules.Rules.Clear(); Rules.Rules.AddRange(next);
        try { SaveRules(); }
        catch { RestoreRules(previous); throw; }
    }
    public void RestoreRules(IEnumerable<SortRule> previous) { var saved = previous.ToArray(); Rules.Rules.Clear(); Rules.Rules.AddRange(saved); }

    public void ScheduleRefresh() { if (!IsDisposed) { refreshTimer.Stop(); refreshTimer.Start(); } }
    private void Schedule(DispatcherTimer timer)
    {
        if (IsDisposed || dispatcher.HasShutdownStarted) return;
        dispatcher.BeginInvoke(() => { if (!IsDisposed) { timer.Stop(); timer.Start(); } });
    }

    private async Task RefreshAllAsync()
    {
        bool changed = await RefreshAsync();
        await RefreshWatchedAsync();
        if (!IsDisposed && canRefresh() && (changed || DateTime.UtcNow - lastGitRefresh > TimeSpan.FromMinutes(2))) await RefreshGitAsync();
    }

    /// <summary>Liest den Bestand und meldet nur tatsächliche Änderungen.</summary>
    public async Task<bool> RefreshAsync()
    {
        if (IsDisposed || !canRefresh()) return false;
        await scanLock.WaitAsync();
        try
        {
            var snapshot = await Task.Run(() => (Files: Repository.Scan(lifetime.Token), Directories: Repository.ScanDirectories(lifetime.Token), Areas: Repository.Areas));
            if (IsDisposed) return false;
            bool changed = !scanned || !Files.SequenceEqual(snapshot.Files) || !Directories.SequenceEqual(snapshot.Directories) || !Areas.SequenceEqual(snapshot.Areas);
            if (changed)
            {
                scanned = true; Files = snapshot.Files; Directories = snapshot.Directories; Areas = snapshot.Areas;
                monitor.RefreshAreas(); SnapshotChanged?.Invoke();
            }
            if (changed || !indexReady && IndexTask.IsCompleted) StartIndexing();
            return changed;
        }
        catch (OperationCanceledException) when (IsDisposed) { return false; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Failed?.Invoke("Dateibestand konnte nicht vollständig gelesen werden: " + ex.Message); return false; }
        finally { scanLock.Release(); }
    }

    private void StartIndexing()
    {
        indexCancellation?.Cancel(); indexReady = false;
        indexCancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        IndexTask = IndexAsync(IndexTask, Files, indexCancellation.Token);
    }

    private async Task IndexAsync(Task previous, IReadOnlyList<ArchiveFile> snapshot, CancellationToken cancellation)
    {
        await previous;
        if (cancellation.IsCancellationRequested) return;
        try
        {
            IndexStatusChanged?.Invoke("Inhalte werden für die Suche gelesen …");
            // Ein begonnenes Dokument wird zu Ende gelesen; erst danach greift der Abbruch.
            await Search.UpdateAsync(snapshot, (path, _) => PreviewWorker.ReadAsync(path, lifetime.Token), cancellation);
            if (IsDisposed) return;
            indexReady = true;
            IndexStatusChanged?.Invoke(Search.Limited ? "Inhaltssuche bereit · einige Textauszüge begrenzt" : "Inhaltssuche bereit");
            IndexReady?.Invoke();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is not OutOfMemoryException) { if (!IsDisposed) IndexStatusChanged?.Invoke("Inhaltssuche nicht verfügbar: " + ex.Message); }
    }

    public async Task RefreshGitAsync()
    {
        if (IsDisposed) return;
        lastGitRefresh = DateTime.UtcNow;
        string local, remote;
        try
        {
            var state = await Git.StatusAsync(lifetime.Token);
            local = GitStatusText.Local(state); remote = GitStatusText.Remote(state);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { local = "Lokaler Stand nicht lesbar"; remote = "Stand nicht verfügbar"; }
        if (!IsDisposed) GitChanged?.Invoke(local, remote);
    }

    public async Task RefreshWatchedAsync()
    {
        if (IsDisposed) return;
        watchMonitor.Follow(Watched.Folders);
        IReadOnlyList<WatchedFile> found;
        try { found = await Task.Run(() => Watched.Scan(lifetime.Token), lifetime.Token); }
        catch (OperationCanceledException) { return; }
        if (IsDisposed) return;
        NewFiles = found; NewFilesChanged?.Invoke();
    }

    public IReadOnlyList<ArchiveEntry> InboxEntries() => ArchiveBrowser.List(Files, "Eingang", directories: Directories);

    public void Dispose()
    {
        if (IsDisposed) return;
        IsDisposed = true;
        credentialSession.Dispose();
        lifetime.Cancel(); refreshTimer.Stop(); watchTimer.Stop(); monitor.Dispose(); watchMonitor.Dispose();
    }
}
