using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using AblageLotse.Core;

namespace AblageLotse.App;

/// <summary>Hauptfenster: verbindet Sitzung, Aktionen und Ansicht. Fachliche Abläufe liegen in den jeweiligen Klassen.</summary>
public partial class MainWindow : Window, IUserPrompts
{
    private readonly string? initialRoot;
    private readonly string? settingsFailure;
    private readonly EditorHost editors;
    private AppSettings settings;
    private string? lastCopy;
    private bool ready, disposed;

    internal SettingsStore SettingsStore { get; }
    internal OperationRunner Operations { get; }
    internal ViewHistory History { get; } = new();
    internal EntryDragDrop Drag { get; }
    internal ArchiveSession? Session { get; private set; }
    internal EntryActions? Entries { get; private set; }
    internal ImportActions? Imports { get; private set; }
    internal AreaActions? AreaCommands { get; private set; }
    internal string? LastCopy => lastCopy;

    public MainWindow(string profile, string? root, string? theme)
    {
        SettingsStore = new(profile);
        try { settings = SettingsStore.Load(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { settings = new(); settingsFailure = "Die Einstellungen sind beschädigt. Bitte den Archivordner erneut verbinden."; }
        initialRoot = root ?? (Directory.Exists(settings.Repository) ? settings.Repository : DiscoverRoot());
        if (theme != null) settings = settings with { Theme = theme };
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width); Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Operations = new(this) { Completed = RefreshAfterOperationAsync };
        Operations.BusyChanged += SetBusy;
        editors = new(this);
        Drag = new(this, FileGrid, FilePanel, () => Session != null && !Operations.IsRunning, () => CurrentFolder, SetStatus,
            MoveDroppedAsync, paths => Imports?.ImportAsync(paths, CurrentFolder) ?? Task.CompletedTask, () => Session?.ScheduleRefresh());
        PreviewHost.Child = DetailsPreview;
        detailsTimer.Tick += (_, _) => { detailsTimer.Stop(); ShowDetails(); };
        PreviewKeyDown += HandleNavigationKeys; PreviewKeyDown += HandleFileKeys; PreviewMouseDown += HandleNavigationMouse;
        ThemeBox.SelectedIndex = settings.Theme switch { "Hell" or "light" => 1, "Dunkel" or "dark" => 2, _ => 0 };
        ThemePalette.Apply(ThemeBox.SelectedIndex);
        WindowPlacement.Restore(this, settings);
        SystemEvents.UserPreferenceChanged += OnSystemThemeChanged;
        ready = true;
        NewFolderButton.IsEnabled = RestoreCollectionsButton.IsEnabled = false;
    }

    public async Task InitializeAsync()
    {
        if (initialRoot != null)
        {
            try { await ConnectAsync(initialRoot); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { SetStatus("Archiv konnte nicht verbunden werden: " + ex.Message); }
        }
        if (settingsFailure != null) SetStatus(settingsFailure);
    }

    private static string? DiscoverRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
            for (var directory = new DirectoryInfo(start); directory != null; directory = directory.Parent)
                if ((Directory.Exists(Path.Combine(directory.FullName, ".git")) || File.Exists(Path.Combine(directory.FullName, ".git"))) &&
                    !ArchiveRepository.IsProgramRepository(directory.FullName) &&
                    ArchiveAreas.ForRoot(directory.FullName).Any(a => Directory.Exists(Path.Combine(directory.FullName, a)))) return directory.FullName;
        return null;
    }

    private async Task ConnectAsync(string root)
    {
        if (Operations.IsRunning) return;
        // Erst vollständig öffnen; bei einem Fehler bleibt die bisherige Verbindung bestehen.
        var next = new ArchiveSession(root, SettingsStore, () => !Operations.IsRunning && Drag.Active == null, this);
        Session?.Dispose();
        Session = next;
        var context = new ActionContext(next, Operations, this);
        Entries = new(context); Imports = new(context); AreaCommands = new(context);
        Entries.Renamed += OnRenamed; AreaCommands.Deleted += area => { History.RemoveBelow(area); contextEntry = null; };
        next.SnapshotChanged += OnSnapshotChanged;
        next.IndexStatusChanged += text => { if (Session == next) SearchInfo.Text = text; };
        next.IndexReady += () => { if (Session == next && SearchBox.Text.Trim().Length > 0) FilterFiles(); };
        next.GitChanged += (local, remote) => { if (Session == next) { LocalGitLabel.Text = local; RemoteGitLabel.Text = remote; } };
        next.NewFilesChanged += ShowNewFiles;
        next.Failed += SetStatus;
        lastCopy = null; OpenCopyButton.Visibility = Visibility.Collapsed;
        CurrentFolder = ""; Navigate(""); History.Clear(); ShowNewFiles();
        settings = settings with { Repository = next.Repository.Root }; SettingsStore.Save(settings);
        RepositoryLabel.Text = Path.GetFileName(next.Repository.Root); RepositoryLabel.ToolTip = next.Repository.Root;
        await next.RefreshAsync();
        if (Session != next) return;
        // Ein umgezogener oder entfernter Ordner führt still zum nächsten vorhandenen Elternordner.
        if (settings.LastFolder is { Length: > 0 } saved && ArchiveAreas.NearestExisting(saved, folder => next.Folders.Contains(folder, StringComparer.OrdinalIgnoreCase)) is { Length: > 0 } last)
        { Navigate(last); History.Clear(); UpdateNavigationButtons(); }
        SetStatus("Bereit.");
        await next.RefreshGitAsync();
    }

    private async Task RefreshAfterOperationAsync()
    {
        if (Session is not { } session || disposed) return;
        await session.RefreshAsync(); await session.RefreshGitAsync();
    }

    private void OnSnapshotChanged()
    {
        if (Session is not { } session) return;
        while (CurrentFolder.Length > 0 && !ArchiveAreas.IsArea(CurrentFolder) && !session.Directories.Contains(CurrentFolder, StringComparer.OrdinalIgnoreCase)) CurrentFolder = ArchiveBrowser.Parent(CurrentFolder);
        InboxItem.Content = $"Eingang ({session.Files.Count(f => f.Area == "Eingang")})";
        RefreshSidebar(); FilterFiles();
    }

    private void OnRenamed(ArchiveMove move)
    {
        string Map(string path) => path.Equals(move.Source, StringComparison.OrdinalIgnoreCase) || path.StartsWith(move.Source + "/", StringComparison.OrdinalIgnoreCase)
            ? move.Destination + path[move.Source.Length..] : path;
        CurrentFolder = Map(CurrentFolder); History.Map(Map);
    }

    internal void SetBusy(bool busy)
    {
        BusyProgress.Visibility = CancelButton.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        foreach (var button in VisualTree.Descendants<Button>((DependencyObject)Content)) if (button != CancelButton) button.IsEnabled = !busy;
        if (WindowFrame.GetActions(this) is UIElement actions) actions.IsEnabled = !busy;
        FileGrid.IsEnabled = AreaList.IsEnabled = SearchBox.IsEnabled = !busy;
        NewFolderButton.IsEnabled = RestoreCollectionsButton.IsEnabled = !busy && Session != null;
        SearchHere.IsEnabled = !busy && CurrentFolder.Length > 0;
        UpdateNavigationButtons();
    }

    public void SetStatus(string message) { if (!disposed) StatusText.Text = message; }
    void IUserPrompts.ShowError(string message, string title) => AppMessage.Show(this, message, title);
    bool IUserPrompts.Confirm(string message, string title) => AppMessage.Show(this, message, title, MessageBoxButton.YesNo) == MessageBoxResult.Yes;
    string? IUserPrompts.AskName(string title, string description, string initial) => TextPrompt.Ask(this, title, description, initial);
    char[]? IUserPrompts.AskPassphrase(bool newArchive) => disposed ? null : PassphraseWindow.Ask(this, newArchive);
    CredentialChoice IUserPrompts.ChooseCredentials(CredentialConflict conflict) => disposed ? CredentialChoice.Cancel : CredentialConflictWindow.Ask(this, conflict);
    void IUserPrompts.ShowReport(IReadOnlyList<ImportResult> report) { if (!disposed) ReportWindow.Show(this, report); }

    private void Theme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!ready) return;
        settings = settings with { Theme = ThemeBox.SelectedIndex switch { 1 => "Hell", 2 => "Dunkel", _ => "System" } };
        ThemePalette.Apply(ThemeBox.SelectedIndex);
        try { SettingsStore.Save(settings); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { SetStatus("Farbschema konnte nicht gespeichert werden."); }
    }
    private void OnSystemThemeChanged(object sender, UserPreferenceChangedEventArgs e) { if (!disposed) Dispatcher.BeginInvoke(() => ThemePalette.Apply(ThemeBox.SelectedIndex)); }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!editors.CloseAll()) { e.Cancel = true; return; }
        if (settingsFailure == null)
        {
            settings = WindowPlacement.Capture(this, settings) with { LastFolder = CurrentFolder };
            try { SettingsStore.Save(settings); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Die Fensterposition darf das Beenden nicht verhindern. */ }
        }
        DisposeServices();
    }

    public void DisposeServices()
    {
        if (disposed) return;
        disposed = true;
        Operations.Cancel(); Session?.Dispose(); detailsTimer.Stop(); DetailsPreview.Dispose();
        SystemEvents.UserPreferenceChanged -= OnSystemThemeChanged;
    }
}
