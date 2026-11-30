namespace AblageLotse.Core;

/// <summary>Beobachtet nur Datenbereiche. Ein periodischer Vollabgleich fängt verlorene Ereignisse auf.</summary>
public sealed class ArchiveMonitor : IDisposable
{
    private readonly List<FileSystemWatcher> watchers = [];
    private readonly Dictionary<string, FileSystemWatcher> areas = new(StringComparer.OrdinalIgnoreCase);
    private readonly string root;
    private readonly Timer fallback;
    public event EventHandler? Changed;
    public ArchiveMonitor(string root)
    {
        this.root = root;
        RefreshAreas();
        var parent = new FileSystemWatcher(root) { NotifyFilter = NotifyFilters.DirectoryName };
        parent.Created += OnChange; parent.Deleted += OnChange; parent.Renamed += OnChange; parent.EnableRaisingEvents = true;
        watchers.Add(parent);
        fallback = new Timer(_ => Changed?.Invoke(this, EventArgs.Empty), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
    }
    public void RefreshAreas()
    {
        foreach (var stale in areas.Keys.Where(p => !Directory.Exists(p)).ToArray())
        { areas[stale].Dispose(); watchers.Remove(areas[stale]); areas.Remove(stale); }
        foreach (var area in ArchiveAreas.ForRoot(root))
        {
            var path = Path.Combine(root, area);
            if (!Directory.Exists(path) || areas.ContainsKey(path)) continue;
            ArchiveRepository.AssertNoLinks(path);
            var watcher = new FileSystemWatcher(path) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size, InternalBufferSize = 32768 };
            watcher.Changed += OnChange; watcher.Created += OnChange; watcher.Deleted += OnChange; watcher.Renamed += OnChange;
            watcher.Error += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
            watcher.EnableRaisingEvents = true;
            watchers.Add(watcher);
            areas.Add(path, watcher);
        }
    }
    private void OnChange(object sender, FileSystemEventArgs args) => Changed?.Invoke(this, EventArgs.Empty);
    public void Dispose() { fallback.Dispose(); foreach (var watcher in watchers) watcher.Dispose(); }
}
