using System.Text.Json;

namespace AblageLotse.Core;

public sealed record WatchedFile(string Path, string Folder, long Size, DateTime ModifiedUtc)
{
    public string Name => System.IO.Path.GetFileName(Path);
    public string FolderName => System.IO.Path.GetFileName(Folder);
    public string SizeLabel => Size < 1024 ? $"{Size} B" : Size < 1048576 ? $"{Size / 1024d:N1} KB" : $"{Size / 1048576d:N1} MB";
    internal string Key => $"{Name}|{Size}|{ModifiedUtc.Ticks}";
}

/// <summary>
/// Meldet neue Dateien unmittelbar in ausgewählten Ordnern. Es wird nichts kopiert oder verändert;
/// beim Hinzufügen vorhandene Dateien gelten als bekannt.
/// </summary>
public sealed class WatchedFolders
{
    public const int MaxFolders = 10;
    private static readonly HashSet<string> Unfinished = new([".crdownload", ".part", ".partial", ".tmp", ".download", ".opdownload"], StringComparer.OrdinalIgnoreCase);
    private readonly object access = new();
    private readonly Dictionary<string, HashSet<string>> known = new(StringComparer.OrdinalIgnoreCase);
    private readonly string file, archiveRoot;
    private bool damaged;

    public WatchedFolders(string file, string archiveRoot)
    {
        this.file = file; this.archiveRoot = Normalize(archiveRoot);
        if (!File.Exists(file)) return;
        try
        {
            var saved = JsonSerializer.Deserialize<WatchFile>(File.ReadAllText(file));
            if (saved?.SchemaVersion != 1 || saved.Folders == null) throw new InvalidDataException();
            foreach (var folder in saved.Folders) known[Normalize(folder.Path)] = [.. folder.Known];
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NullReferenceException)
        { known.Clear(); damaged = true; /* Eine beschädigte Liste wird nicht überschrieben. */ }
    }

    public IReadOnlyList<string> Folders { get { lock (access) return known.Keys.Order(StringComparer.CurrentCultureIgnoreCase).ToArray(); } }

    public void Add(string path)
    {
        path = Normalize(path);
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException("Der Ordner ist nicht vorhanden.");
        ArchiveRepository.AssertNoLinks(path);
        if (Inside(path, archiveRoot) || Inside(archiveRoot, path)) throw new InvalidDataException("Der Ordner überschneidet sich mit deiner Ablage. Bitte einen anderen wählen.");
        lock (access)
        {
            if (known.ContainsKey(path)) return;
            if (known.Count >= MaxFolders) throw new InvalidDataException($"Es lassen sich höchstens {MaxFolders} Ordner überwachen.");
            var existing = Enumerate(path, includeUnfinished: true).Select(f => f.Key).ToHashSet();
            Change(() => known[path] = existing);
        }
    }

    public void Remove(string path) { lock (access) Change(() => known.Remove(Normalize(path))); }

    /// <summary>Neue, fertig geschriebene Dateien. Nicht erreichbare Ordner werden übersprungen.</summary>
    public IReadOnlyList<WatchedFile> Scan(CancellationToken cancellation = default)
    {
        KeyValuePair<string, string[]>[] snapshot;
        lock (access) snapshot = known.Select(k => KeyValuePair.Create(k.Key, k.Value.ToArray())).ToArray();
        var result = new List<WatchedFile>();
        foreach (var (folder, keys) in snapshot)
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                if (!Directory.Exists(folder)) continue;
                ArchiveRepository.AssertNoLinks(folder);
                var seen = keys.ToHashSet();
                result.AddRange(Enumerate(folder, includeUnfinished: false).Where(f => !seen.Contains(f.Key) && IsReady(f)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Nächster Abgleich versucht es erneut. */ }
        }
        return result.OrderByDescending(f => f.ModifiedUtc).ToArray();
    }

    public void MarkHandled(IEnumerable<WatchedFile> files)
    {
        lock (access)
            Change(() =>
            {
                foreach (var group in files.GroupBy(f => f.Folder, StringComparer.OrdinalIgnoreCase))
                {
                    if (!known.TryGetValue(group.Key, out var keys)) continue;
                    var updated = new HashSet<string>(keys); updated.UnionWith(group.Select(f => f.Key));
                    // Nicht mehr vorhandene Einträge aufräumen, damit die Liste nicht unbegrenzt wächst.
                    if (Directory.Exists(group.Key)) updated.IntersectWith(Enumerate(group.Key, includeUnfinished: true).Select(f => f.Key).ToHashSet());
                    known[group.Key] = updated;
                }
            });
    }

    private static IEnumerable<WatchedFile> Enumerate(string folder, bool includeUnfinished)
    {
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Offline, IgnoreInaccessible = true };
        foreach (var info in new DirectoryInfo(folder).EnumerateFiles("*", options))
        {
            if (!includeUnfinished && (Unfinished.Contains(info.Extension) || info.Name.StartsWith("~$", StringComparison.Ordinal))) continue;
            WatchedFile item;
            try { item = new(info.FullName, folder, info.Length, info.LastWriteTimeUtc); }
            catch (IOException) { continue; }
            yield return item;
        }
    }

    private static bool IsReady(WatchedFile item)
    {
        if (item.Size == 0 || DateTime.UtcNow - item.ModifiedUtc is { TotalSeconds: >= 0 and < 2 }) return false;
        try { using var stream = new FileStream(item.Path, FileMode.Open, FileAccess.Read, FileShare.Read); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static bool Inside(string path, string parent) => path.Equals(parent, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(Path.EndsInDirectorySeparator(parent) ? parent : parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private void Change(Action change)
    {
        if (damaged) throw new IOException("Die gespeicherte Ordnerliste ist beschädigt und wird nicht überschrieben.");
        var previous = known.ToDictionary(k => k.Key, k => k.Value);
        try
        {
            change();
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            AtomicFiles.WriteText(file, JsonSerializer.Serialize(new WatchFile(1, known.Select(k => new WatchEntry(k.Key, k.Value.Order(StringComparer.Ordinal).ToArray())).ToArray())));
        }
        catch { known.Clear(); foreach (var pair in previous) known[pair.Key] = pair.Value; throw; }
    }

    private sealed record WatchEntry(string Path, string[] Known);
    private sealed record WatchFile(int SchemaVersion, WatchEntry[] Folders);
}

/// <summary>Meldet Bewegungen in den überwachten Ordnern. Verlorene Ereignisse fängt der regelmäßige Abgleich auf.</summary>
public sealed class WatchedFolderMonitor : IDisposable
{
    private readonly Dictionary<string, FileSystemWatcher> watchers = new(StringComparer.OrdinalIgnoreCase);
    public event EventHandler? Changed;

    public void Follow(IReadOnlyList<string> folders)
    {
        foreach (var stale in watchers.Keys.Where(k => !folders.Contains(k, StringComparer.OrdinalIgnoreCase) || !Directory.Exists(k)).ToArray())
        { watchers[stale].Dispose(); watchers.Remove(stale); }
        foreach (var folder in folders.Where(f => !watchers.ContainsKey(f)))
        {
            try
            {
                if (!Directory.Exists(folder)) continue;
                var watcher = new FileSystemWatcher(folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
                watcher.Created += Raise; watcher.Changed += Raise; watcher.Renamed += Raise; watcher.Deleted += Raise;
                watcher.EnableRaisingEvents = true; watchers[folder] = watcher;
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { /* Der regelmäßige Abgleich bleibt aktiv. */ }
        }
    }
    private void Raise(object sender, FileSystemEventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
    public void Dispose() { foreach (var watcher in watchers.Values) watcher.Dispose(); watchers.Clear(); }
}
