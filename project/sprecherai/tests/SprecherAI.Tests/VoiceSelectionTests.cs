using SprecherAI.Application;
using static SprecherAI.Tests.MainViewModelFixture;

namespace SprecherAI.Tests;

/// <summary>Stimmenauswahl im Hauptfenster: Laden, Fortsetzen, Zwischenspeicher und Favoriten.</summary>
public sealed class VoiceSelectionTests
{
    [Fact(DisplayName = "Alle Katalogseiten werden geladen und lokal nach Name und Einsatzbereich gefiltert")]
    [Trait("Category", "Funktion:stimmen")]
    public async Task Initialization_LoadsAllPagesAndSearchesBeyondFirstPageLocally()
    {
        await using var fixture = new MainViewModelFixture((token, _) => Task.FromResult(token is null
            ? new VoicePage([Voice("z", "Zora", "podcast")], "1", 2)
            : new VoicePage([Voice("a", "Anna", "news"), Voice("z", "Zora", "podcast")], null, 2)));
        await fixture.Model.InitializeAsync(CancellationToken.None);
        Assert.Equal(["Anna", "Zora"], fixture.Model.Voices.Select(voice => voice.Name));
        Assert.Equal([null, "1"], fixture.Api.Tokens);
        fixture.Model.VoiceSearchText = " AN ";
        fixture.Model.SelectedVoicePurpose = "Nachrichten";
        Assert.Equal("a", Assert.Single(fixture.Model.Voices).VoiceId);
        Assert.Contains("Nachrichten", fixture.Model.Voices[0].DisplayName);
        fixture.Model.SelectedVoicePurpose = "Podcasts";
        Assert.Empty(fixture.Model.Voices);
        Assert.Null(fixture.Model.SelectedVoice);
        Assert.False(fixture.Model.CanGenerate);
        Assert.Contains("Keine passende Stimme", fixture.Model.VoiceSearchStatus);
        fixture.Model.VoiceSearchText = "";
        fixture.Model.SelectedVoicePurpose = VoiceCatalog.AllPurposes;
        Assert.Equal(2, fixture.Model.Voices.Count);
        Assert.Equal(2, fixture.Api.Tokens.Count);
        Assert.Contains("vollständig", fixture.Model.VoiceSearchStatus);
    }

    [Fact(DisplayName = "Abgebrochenes Laden behält geladene Stimmen und setzt an der offenen Seite fort")]
    [Trait("Category", "Funktion:stimmen")]
    public async Task Cancellation_KeepsLoadedVoicesAndResumesAtUnfinishedPage()
    {
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pause = true;
        await using var fixture = new MainViewModelFixture(async (token, cancellation) =>
        {
            if (token is null) return new VoicePage([Voice("a", "Anna")], "1", 2);
            if (pause)
            {
                waiting.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellation);
            }
            return new VoicePage([Voice("b", "Beate")], null, 2);
        });
        var loading = fixture.Model.InitializeAsync(CancellationToken.None);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(fixture.Model.IsSearchingVoices);
        fixture.Model.CancelVoiceLoadingCommand.Execute(null);
        await loading;
        Assert.Single(fixture.Model.Voices);
        Assert.Contains("abgebrochen", fixture.Model.VoiceSearchStatus);
        Assert.True(fixture.Model.CanLoadMoreVoices);
        pause = false;
        await ExecuteLoadAsync(fixture.Model, fixture.Model.LoadMoreVoicesCommand);
        Assert.Equal([null, "1", "1"], fixture.Api.Tokens);
        Assert.Equal(2, fixture.Model.Voices.Count);
        Assert.False(fixture.Model.CanLoadMoreVoices);
    }

    [Fact(DisplayName = "Eine fehlgeschlagene Seite lässt sich ohne Dubletten und ohne Filterverlust wiederholen")]
    [Trait("Category", "Funktion:stimmen")]
    public async Task FailedPage_CanBeRetriedWithoutDuplicatesOrLosingFilters()
    {
        var fail = true;
        await using var fixture = new MainViewModelFixture((token, _) => token is null
            ? Task.FromResult(new VoicePage([Voice("a", "Anna")], "1", 2))
            : fail ? throw new HttpRequestException("Synthetischer Netzwerkfehler")
            : Task.FromResult(new VoicePage([Voice("b", "Beate", "podcast")], null, 2)));
        await fixture.Model.InitializeAsync(CancellationToken.None);
        Assert.Single(fixture.Model.Voices);
        Assert.Contains("fehlgeschlagen", fixture.Model.VoiceSearchStatus);
        Assert.DoesNotContain("vollständig", fixture.Model.VoiceSearchStatus);
        fixture.Model.SelectedVoicePurpose = "Podcasts";
        fixture.Model.VoiceSearchText = "bea";
        fail = false;
        await ExecuteLoadAsync(fixture.Model, fixture.Model.LoadMoreVoicesCommand);
        Assert.Equal("b", Assert.Single(fixture.Model.Voices).VoiceId);
        Assert.Equal(2, fixture.Model.VoiceCount);
        Assert.All(fixture.Api.Queries, query => Assert.Equal("", query));
    }

    [Fact(DisplayName = "Ein Teilkatalog wird nach dem Neustart wiederhergestellt und fortgesetzt")]
    [Trait("Category", "Funktion:stimmen")]
    public async Task PartialCatalog_IsRestoredAndContinuedAfterRestart()
    {
        var fail = true;
        await using var fixture = new MainViewModelFixture((token, _) => token is null
            ? Task.FromResult(new VoicePage([Voice("a", "Anna")], "1", 2))
            : fail ? throw new HttpRequestException("Synthetischer Abbruch")
            : Task.FromResult(new VoicePage([Voice("b", "Beate")], null, 2)));
        await fixture.Model.InitializeAsync(CancellationToken.None);
        fail = false;
        var restarted = fixture.CreateModel();
        await restarted.InitializeAsync(CancellationToken.None);
        Assert.Equal([null, "1", "1"], fixture.Api.Tokens);
        Assert.Equal(2, restarted.Voices.Count);
        Assert.False(restarted.CanLoadMoreVoices);
    }

    [Fact(DisplayName = "Ausdrückliches Aktualisieren ersetzt den Katalog und speichert das neue Ergebnis")]
    [Trait("Category", "Funktion:stimmen")]
    public async Task ExplicitRefresh_ReplacesCatalogAndPersistsNewResult()
    {
        var refreshing = false;
        await using var fixture = new MainViewModelFixture((_, _) => Task.FromResult(refreshing
            ? new VoicePage([Voice("b", "Beate")], null, 1)
            : new VoicePage([Voice("a", "Anna")], null, 1)));
        await fixture.Model.InitializeAsync(CancellationToken.None);
        refreshing = true;
        await ExecuteLoadAsync(fixture.Model, fixture.Model.SearchVoicesCommand);
        Assert.Equal("b", Assert.Single(fixture.Model.Voices).VoiceId);
        var restarted = fixture.CreateModel();
        await restarted.InitializeAsync(CancellationToken.None);
        Assert.Equal("b", Assert.Single(restarted.Voices).VoiceId);
        Assert.Equal(2, fixture.Api.Tokens.Count);
    }

    [Fact(DisplayName = "Fehlgeschlagenes Aktualisieren erhält den bisherigen vollständigen Katalog auf der Platte und im Speicher")]
    [Trait("Category", "Funktion:stimmen")]
    public async Task RefreshFailure_PreservesPreviousCompleteCatalogOnDiskAndInMemory()
    {
        var refreshing = false;
        await using var fixture = new MainViewModelFixture((token, _) => !refreshing
            ? Task.FromResult(new VoicePage([Voice("a", "Anna"), Voice("b", "Beate")], null, 2))
            : token is null ? Task.FromResult(new VoicePage([Voice("c", "Clara")], "1", 3))
            : throw new HttpRequestException("Synthetischer Netzwerkfehler"));
        await fixture.Model.InitializeAsync(CancellationToken.None);
        refreshing = true;
        await ExecuteLoadAsync(fixture.Model, fixture.Model.SearchVoicesCommand);
        Assert.Equal(["a", "b"], fixture.Model.Voices.Select(voice => voice.VoiceId));
        Assert.Contains("fehlgeschlagen", fixture.Model.VoiceSearchStatus);
        var restarted = fixture.CreateModel();
        await restarted.InitializeAsync(CancellationToken.None);
        Assert.Equal(["a", "b"], restarted.Voices.Select(voice => voice.VoiceId));
        Assert.Equal(3, fixture.Api.Tokens.Count);
    }

    [Fact(DisplayName = "Ein beschädigter Zwischenspeicher wird neu aufgebaut, ohne die Stimmenauswahl zu blockieren")]
    [Trait("Category", "Funktion:stimmen")]
    public async Task CorruptCache_IsRebuiltWithoutBlockingVoiceSelection()
    {
        await using var fixture = new MainViewModelFixture((_, _) => Task.FromResult(new VoicePage([Voice("a", "Anna")], null, 1)));
        Directory.CreateDirectory(Path.Combine(fixture.Root, "cache"));
        await File.WriteAllTextAsync(Path.Combine(fixture.Root, "cache", "voices-de-v1.json"), "{defekt");
        await fixture.Model.InitializeAsync(CancellationToken.None);
        Assert.Equal("a", Assert.Single(fixture.Model.Voices).VoiceId);
        var restarted = fixture.CreateModel();
        await restarted.InitializeAsync(CancellationToken.None);
        Assert.Single(fixture.Api.Tokens);
    }

    [Fact(DisplayName = "Ein nicht beschreibbarer Zwischenspeicher lässt den geladenen Katalog nutzbar")]
    [Trait("Category", "Funktion:stimmen")]
    public async Task CacheWriteFailure_LeavesNetworkCatalogUsable()
    {
        await using var fixture = new MainViewModelFixture((_, _) => Task.FromResult(new VoicePage([Voice("a", "Anna")], null, 1)));
        Directory.CreateDirectory(fixture.Root);
        await File.WriteAllTextAsync(Path.Combine(fixture.Root, "cache"), "Synthetisch gesperrtes Speicherziel");
        await fixture.Model.InitializeAsync(CancellationToken.None);
        Assert.Equal("a", Assert.Single(fixture.Model.Voices).VoiceId);
        Assert.Contains("nicht lokal gespeichert", fixture.Model.VoiceSearchStatus);
        Assert.False(fixture.Model.IsSearchingVoices);
    }

    [Fact(DisplayName = "Favoriten und Kommentare überstehen Neustart und Aktualisierung und gelangen nicht in den öffentlichen Katalog")]
    [Trait("Category", "Funktion:stimmen")]
    public async Task FavoritesAndComments_SurviveRestartAndCatalogRefreshWithoutEnteringPublicCache()
    {
        await using var fixture = new MainViewModelFixture((_, _) => Task.FromResult(new VoicePage([Voice("a", "Anna", "news"), Voice("b", "Beate")], null, 2)));
        await fixture.Model.InitializeAsync(CancellationToken.None);
        fixture.Model.SelectedVoice = fixture.Model.Voices[0];
        Assert.True(await fixture.Model.ToggleFavoriteAsync());
        Assert.True(await fixture.Model.SetFavoriteCommentAsync("a", "Meine ruhige Nachrichtenstimme."));
        Assert.True(fixture.Model.SelectedVoice!.IsFavorite);
        Assert.Contains("Meine ruhige Nachrichtenstimme.", fixture.Model.SelectedVoice.HoverText);
        fixture.Model.OnlyFavorites = true;
        Assert.Single(fixture.Model.Voices);
        await ExecuteLoadAsync(fixture.Model, fixture.Model.SearchVoicesCommand);
        Assert.True(Assert.Single(fixture.Model.Voices).IsFavorite);
        var restarted = fixture.CreateModel();
        await restarted.InitializeAsync(CancellationToken.None);
        restarted.OnlyFavorites = true;
        Assert.Equal("Meine ruhige Nachrichtenstimme.", Assert.Single(restarted.Voices).FavoriteComment);
        var publicCache = await File.ReadAllTextAsync(Path.Combine(fixture.Root, "cache", "voices-de-v1.json"));
        Assert.DoesNotContain("Meine ruhige Nachrichtenstimme", publicCache);
        Assert.DoesNotContain("FavoriteComment", publicCache);
        restarted.SelectedVoice = restarted.Voices[0];
        Assert.True(await restarted.ToggleFavoriteAsync());
        Assert.Empty(restarted.Voices);
        Assert.Null(restarted.SelectedVoice);
    }

    [Fact(DisplayName = "Eine beschädigte Favoritendatei bleibt erhalten und wird nicht versehentlich überschrieben")]
    [Trait("Category", "Funktion:stimmen")]
    public async Task CorruptFavorites_ArePreservedAndCannotBeOverwrittenAccidentally()
    {
        await using var fixture = new MainViewModelFixture((_, _) => Task.FromResult(new VoicePage([Voice("a", "Anna")], null, 1)));
        Directory.CreateDirectory(fixture.Root);
        var path = Path.Combine(fixture.Root, "voice-favorites.json");
        await File.WriteAllTextAsync(path, "{defekt");
        await fixture.Model.InitializeAsync(CancellationToken.None);
        fixture.Model.SelectedVoice = fixture.Model.Voices[0];
        Assert.False(fixture.Model.CanEditFavorite);
        Assert.False(await fixture.Model.ToggleFavoriteAsync());
        Assert.Equal("{defekt", await File.ReadAllTextAsync(path));
    }
}
