using SprecherAI.Application;
using SprecherAI.Infrastructure;

namespace SprecherAI.Tests;

public sealed class VoiceFavoritesStoreTests : IDisposable, IPathProvider
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "SprecherAI-FavoriteTests", Guid.NewGuid().ToString("N"));
    public string Projects => Path.Combine(Root, "projects");
    public string Logs => Path.Combine(Root, "logs");
    public string Output => Path.Combine(Root, "output");

    [Fact]
    public async Task Favorites_RoundTripCommentsAndKeepPreviousFileOnCancelledWrite()
    {
        var store = new JsonVoiceFavoritesStore(this);
        await store.SaveAsync([new("voice-a", "Ruhig für Geschichten.")], CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.SaveAsync([new("voice-b", "Andere Stimme")], cancellation.Token));
        Assert.Equal(new VoiceFavorite("voice-a", "Ruhig für Geschichten."), Assert.Single(await store.ReadAsync(CancellationToken.None)));
        Assert.Empty(Directory.GetFiles(Root, "*.tmp"));
    }

    [Fact]
    public async Task InvalidComment_DoesNotReplacePreviousFavorites()
    {
        var store = new JsonVoiceFavoritesStore(this);
        await store.SaveAsync([new("voice-a", "Erhalten")], CancellationToken.None);
        await Assert.ThrowsAsync<InvalidDataException>(() => store.SaveAsync([new("voice-a", new string('a', 241))], CancellationToken.None));
        Assert.Equal("Erhalten", Assert.Single(await store.ReadAsync(CancellationToken.None)).Comment);
    }

    [Fact]
    public async Task DuplicateVoiceIds_AreRejected()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => new JsonVoiceFavoritesStore(this)
            .SaveAsync([new("voice-a", "Eins"), new("voice-a", "Zwei")], CancellationToken.None));
    }

    public void Dispose() { if (Directory.Exists(Root)) Directory.Delete(Root, true); }
}
