using SprecherAI.Application;
using SprecherAI.Infrastructure;

namespace SprecherAI.Tests;

public sealed class VoiceFavoritesStoreTests : IDisposable, IPathProvider
{
    public string Root { get; } = TestOrdner.Neu("Favoriten");
    public string Projects => Path.Combine(Root, "projects");
    public string Logs => Path.Combine(Root, "logs");
    public string Output => Path.Combine(Root, "output");

    [Fact(DisplayName = "Favoriten bewahren ihre Kommentare, und ein abgebrochenes Speichern erhält die vorige Datei")]
    [Trait("Category", "Funktion:stimmen")]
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

    [Fact(DisplayName = "Zu lange Kommentare und doppelte Stimmenkennungen werden abgelehnt und ersetzen die bisherigen Favoriten nicht")]
    [Trait("Category", "Funktion:stimmen")]
    public async Task InvalidFavorites_AreRejectedWithoutReplacingPreviousFavorites()
    {
        var store = new JsonVoiceFavoritesStore(this);
        await store.SaveAsync([new("voice-a", "Erhalten")], CancellationToken.None);
        await Assert.ThrowsAsync<InvalidDataException>(() => store.SaveAsync([new("voice-a", new string('a', 241))], CancellationToken.None));
        await Assert.ThrowsAsync<InvalidDataException>(() => store.SaveAsync([new("voice-a", "Eins"), new("voice-a", "Zwei")], CancellationToken.None));
        Assert.Equal("Erhalten", Assert.Single(await store.ReadAsync(CancellationToken.None)).Comment);
    }

    public void Dispose() { if (Directory.Exists(Root)) Directory.Delete(Root, true); }
}
