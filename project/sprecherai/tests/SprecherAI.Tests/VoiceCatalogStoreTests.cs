using SprecherAI.Application;
using SprecherAI.Infrastructure;

namespace SprecherAI.Tests;

public sealed class VoiceCatalogStoreTests : IDisposable, IPathProvider
{
    public string Root { get; } = TestOrdner.Neu("Katalog");
    public string Projects => Path.Combine(Root, "projects");
    public string Logs => Path.Combine(Root, "logs");
    public string Output => Path.Combine(Root, "output");

    [Fact(DisplayName = "Der gespeicherte Katalog bewahrt die Metadaten ohne Anzeigefelder")]
    [Trait("Category", "Funktion:stimmen")]
    public async Task Snapshot_RoundTripsMetadataWithoutPresentationFields()
    {
        var store = new JsonVoiceCatalogStore(this);
        var snapshot = Snapshot("a");
        await store.SaveAsync(snapshot, CancellationToken.None);
        var saved = await store.ReadAsync(CancellationToken.None);
        Assert.Equal(snapshot.Voices, saved!.Voices);
        Assert.Equal("Anna (Podcasts)", saved.Voices[0].DisplayName);
        var text = await File.ReadAllTextAsync(Path.Combine(Root, "cache", "voices-de-v1.json"));
        Assert.DoesNotContain("DisplayName", text);
        Assert.DoesNotContain("DisplayDescription", text);
    }

    [Fact(DisplayName = "Ein abgebrochenes Speichern erhält die vorige Katalogdatei und räumt die Zwischendatei weg")]
    [Trait("Category", "Funktion:stimmen")]
    public async Task CancelledWrite_PreservesPreviousFileAndRemovesTemporaryFile()
    {
        var store = new JsonVoiceCatalogStore(this);
        await store.SaveAsync(Snapshot("a"), CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.SaveAsync(Snapshot("b"), cancellation.Token));
        Assert.Equal("a", (await store.ReadAsync(CancellationToken.None))!.Voices[0].VoiceId);
        Assert.Empty(Directory.GetFiles(Path.Combine(Root, "cache"), "*.tmp"));
    }

    [Theory(DisplayName = "Ein ungültiger Katalogstand wird beim Lesen abgelehnt")]
    [Trait("Category", "Funktion:stimmen")]
    [InlineData(2, null, true)]
    [InlineData(1, "1", true)]
    [InlineData(1, null, false)]
    [InlineData(1, "invalid", false)]
    public async Task InvalidSnapshot_IsRejected(int version, string? token, bool complete)
    {
        var store = new JsonVoiceCatalogStore(this);
        await store.SaveAsync(Snapshot("a") with {Version = version, NextPageToken = token, IsComplete = complete}, CancellationToken.None);
        await Assert.ThrowsAsync<InvalidDataException>(() => store.ReadAsync(CancellationToken.None));
    }

    private static VoiceCatalogSnapshot Snapshot(string id) => new(1,
        [new(id, "Anna", "professional", "de", "", null, "", "podcast")], null, 1, true, DateTimeOffset.UtcNow);

    public void Dispose()
    {
        if (Directory.Exists(Root)) Directory.Delete(Root, true);
    }
}
