using System.Text.Json;
using Brieftaube.Core.Sync;

namespace Brieftaube.Core.Storage;

/// <summary>Zuletzt bekannter Stand für die Anzeige beim Start ohne Netz und für die Repository-Auswahl.</summary>
public sealed class AppState
{
    public int SchemaVersion { get; set; } = 1;
    public DateTimeOffset? LastRun { get; set; }
    public string? LastRunMessage { get; set; }
    public string? Account { get; set; }
    public List<RepositorySummary> Repositories { get; set; } = [];
    public List<ProductStatus> Products { get; set; } = [];
}

public sealed record RepositorySummary(string FullName, bool IsPrivate, bool HasReleases);

public sealed class StateStore(string path, ILog log)
{
    public AppState Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<AppState>(File.ReadAllBytes(path)) ?? new AppState() : new AppState();
        }
        catch (JsonException exception)
        {
            // Der Zustand ist nur ein Zwischenspeicher; er wird beim nächsten Abgleich neu aufgebaut.
            log.Warn($"Zustandsdatei unlesbar, sie wird neu aufgebaut: {exception.Message}");
            return new AppState();
        }
    }

    public void Save(AppState state) => AtomicFile.WriteJson(path, state);
}

/// <summary>Antworten mit ETag für bedingte Abfragen (If-None-Match); 304-Antworten zählen nicht gegen das Rate-Limit.</summary>
public interface IResponseCache
{
    bool TryGet(string url, out CachedResponse response);
    void Set(string url, CachedResponse response);
}

public sealed record CachedResponse(string ETag, string Body);

public sealed class MemoryResponseCache : IResponseCache
{
    private readonly Dictionary<string, CachedResponse> Entries = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public bool TryGet(string url, out CachedResponse response)
    {
        lock (_gate) return Entries.TryGetValue(url, out response!);
    }

    public void Set(string url, CachedResponse response)
    {
        lock (_gate) Entries[url] = response;
    }

    public Dictionary<string, CachedResponse> Snapshot()
    {
        lock (_gate) return new Dictionary<string, CachedResponse>(Entries, StringComparer.Ordinal);
    }
}

public sealed class FileResponseCache(string path, ILog log) : IResponseCache
{
    private readonly MemoryResponseCache _memory = Load(path, log);

    public bool TryGet(string url, out CachedResponse response) => _memory.TryGet(url, out response);
    public void Set(string url, CachedResponse response) => _memory.Set(url, response);
    public void Save() => AtomicFile.WriteJson(path, _memory.Snapshot());

    private static MemoryResponseCache Load(string path, ILog log)
    {
        var cache = new MemoryResponseCache();
        try
        {
            if (File.Exists(path))
            {
                foreach (var (url, response) in JsonSerializer.Deserialize<Dictionary<string, CachedResponse>>(File.ReadAllBytes(path)) ?? [])
                {
                    cache.Set(url, response);
                }
            }
        }
        catch (JsonException exception)
        {
            log.Warn($"Abfragespeicher unlesbar, er wird neu aufgebaut: {exception.Message}");
        }
        return cache;
    }
}
