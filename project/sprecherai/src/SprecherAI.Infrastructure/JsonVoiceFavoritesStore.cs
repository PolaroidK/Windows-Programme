using System.Text.Json;
using SprecherAI.Application;

namespace SprecherAI.Infrastructure;

public sealed class JsonVoiceFavoritesStore(IPathProvider paths) : IVoiceFavoritesStore
{
    private string FilePath => Path.Combine(paths.Root, "voice-favorites.json");

    public async Task<IReadOnlyList<VoiceFavorite>> ReadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(FilePath)) return [];
        await using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 16384, true);
        if (stream.Length > 8 * 1024 * 1024) throw new InvalidDataException("Die Favoritendatei ist zu groß.");
        var saved = await JsonSerializer.DeserializeAsync<FavoritesFile>(stream, cancellationToken: cancellationToken);
        if (saved is null || saved.Version != 1 || saved.Favorites is null)
            throw new InvalidDataException("Die gespeicherten Favoriten sind ungültig.");
        Validate(saved.Favorites);
        return saved.Favorites;
    }

    public async Task SaveAsync(IReadOnlyList<VoiceFavorite> favorites, CancellationToken cancellationToken)
    {
        Validate(favorites);
        Directory.CreateDirectory(paths.Root);
        var temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 16384, true))
            {
                await JsonSerializer.SerializeAsync(stream, new FavoritesFile(1, favorites), cancellationToken: cancellationToken);
                await stream.FlushAsync(cancellationToken);
                if (stream.Length > 8 * 1024 * 1024) throw new InvalidDataException("Die Favoritendatei ist zu groß.");
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, FilePath, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private sealed record FavoritesFile(int Version, IReadOnlyList<VoiceFavorite> Favorites);

    private static void Validate(IReadOnlyList<VoiceFavorite> favorites)
    {
        if (favorites.Count > 20000 || favorites.Any(favorite => favorite is null || string.IsNullOrWhiteSpace(favorite.VoiceId) ||
            favorite.VoiceId.Length > 256 || favorite.Comment is null || favorite.Comment.Length > 240) ||
            favorites.Select(favorite => favorite.VoiceId).Distinct(StringComparer.Ordinal).Count() != favorites.Count)
            throw new InvalidDataException("Die gespeicherten Favoriten sind ungültig.");
    }
}
