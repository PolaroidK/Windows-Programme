using System.Text.Json;
using SprecherAI.Application;

namespace SprecherAI.Infrastructure;

/// <summary>Speichert ausschließlich Metadaten der öffentlichen deutschen Stimmenbibliothek.</summary>
public sealed class JsonVoiceCatalogStore(IPathProvider paths) : IVoiceCatalogStore
{
    private const long MaximumBytes = 32 * 1024 * 1024;
    private string CachePath => Path.Combine(paths.Root, "cache", "voices-de-v1.json");

    public async Task<VoiceCatalogSnapshot?> ReadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(CachePath)) return null;
        await using var stream = new FileStream(CachePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
        if (stream.Length > MaximumBytes) throw new InvalidDataException("Der gespeicherte Stimmenkatalog ist zu groß.");
        var snapshot = await JsonSerializer.DeserializeAsync<VoiceCatalogSnapshot>(stream, cancellationToken: cancellationToken);
        if (snapshot is null || snapshot.Version != 1 || snapshot.Voices is null || snapshot.Voices.Count > 100000 ||
            snapshot.Voices.Any(voice => voice is null || string.IsNullOrWhiteSpace(voice.VoiceId) || string.IsNullOrWhiteSpace(voice.Name) ||
                voice.Description is null || voice.Category is null || voice.UseCase is null) || snapshot.TotalCount < 0 ||
            (snapshot.IsComplete ? snapshot.NextPageToken is not null : !int.TryParse(snapshot.NextPageToken, out var page) || page < 1))
            throw new InvalidDataException("Der gespeicherte Stimmenkatalog ist ungültig.");
        return snapshot;
    }

    public async Task SaveAsync(VoiceCatalogSnapshot snapshot, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(CachePath)!);
        var temporary = CachePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            {
                await JsonSerializer.SerializeAsync(stream, snapshot, cancellationToken: cancellationToken);
                await stream.FlushAsync(cancellationToken);
                if (stream.Length > MaximumBytes) throw new InvalidDataException("Der Stimmenkatalog überschreitet die lokale Speichergrenze.");
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, CachePath, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
