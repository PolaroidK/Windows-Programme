using System.ComponentModel;
using System.IO;
using System.Windows.Input;
using SprecherAI.App.ViewModels;
using SprecherAI.Application;
using SprecherAI.Infrastructure;

namespace SprecherAI.Tests;

public sealed class VoiceSelectionTests
{
    [Fact]
    public async Task Initialization_LoadsAllPagesAndSearchesBeyondFirstPageLocally()
    {
        await using var fixture = new Fixture((token, _) => Task.FromResult(token is null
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

    [Fact]
    public async Task Cancellation_KeepsLoadedVoicesAndResumesAtUnfinishedPage()
    {
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pause = true;
        await using var fixture = new Fixture(async (token, cancellation) =>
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

    [Fact]
    public async Task FailedPage_CanBeRetriedWithoutDuplicatesOrLosingFilters()
    {
        var fail = true;
        await using var fixture = new Fixture((token, _) => token is null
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

    private static async Task ExecuteLoadAsync(MainViewModel model, ICommand command)
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(model.VoiceSearchStatus) && !model.IsSearchingVoices) completed.TrySetResult();
        }
        model.PropertyChanged += Changed;
        try
        {
            command.Execute(null);
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally { model.PropertyChanged -= Changed; }
    }

    [Fact]
    public async Task CompleteCatalog_IsRestoredAfterRestartWithoutNetworkRequests()
    {
        await using var fixture = new Fixture((_, _) => Task.FromResult(new VoicePage([Voice("a", "Anna", "news"), Voice("b", "Beate", "podcast")], null, 2)));
        await fixture.Model.InitializeAsync(CancellationToken.None);
        var restarted = fixture.CreateModel();
        await restarted.InitializeAsync(CancellationToken.None);
        Assert.Single(fixture.Api.Tokens);
        Assert.Equal(2, restarted.Voices.Count);
        Assert.Contains("lokal geladen", restarted.VoiceSearchStatus);
        restarted.SelectedVoicePurpose = "Podcasts";
        restarted.VoiceSearchText = "bea";
        Assert.Equal("b", Assert.Single(restarted.Voices).VoiceId);
        Assert.Contains("Podcasts", restarted.Voices[0].DisplayName);
    }

    [Fact]
    public async Task PartialCatalog_IsRestoredAndContinuedAfterRestart()
    {
        var fail = true;
        await using var fixture = new Fixture((token, _) => token is null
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

    [Fact]
    public async Task RefreshFailure_PreservesPreviousCompleteCatalogOnDiskAndInMemory()
    {
        var refreshing = false;
        await using var fixture = new Fixture((token, _) => !refreshing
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

    [Fact]
    public async Task ExplicitRefresh_ReplacesCatalogAndPersistsNewResult()
    {
        var refreshing = false;
        await using var fixture = new Fixture((_, _) => Task.FromResult(refreshing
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

    [Fact]
    public async Task CorruptCache_IsRebuiltWithoutBlockingVoiceSelection()
    {
        await using var fixture = new Fixture((_, _) => Task.FromResult(new VoicePage([Voice("a", "Anna")], null, 1)));
        Directory.CreateDirectory(Path.Combine(fixture.Root, "cache"));
        await File.WriteAllTextAsync(Path.Combine(fixture.Root, "cache", "voices-de-v1.json"), "{defekt");
        await fixture.Model.InitializeAsync(CancellationToken.None);
        Assert.Equal("a", Assert.Single(fixture.Model.Voices).VoiceId);
        var restarted = fixture.CreateModel();
        await restarted.InitializeAsync(CancellationToken.None);
        Assert.Single(fixture.Api.Tokens);
    }

    [Fact]
    public async Task Full8192VoiceDownload_IsKeptAcrossRestart()
    {
        await using var fixture = new Fixture((token, _) =>
        {
            var page = token is null ? 0 : int.Parse(token);
            var voices = Enumerable.Range(page * 100, Math.Min(100, 8192 - page * 100))
                .Select(index => Voice(index.ToString(), $"Stimme {index:0000}")).ToArray();
            return Task.FromResult(new VoicePage(voices, page < 81 ? (page + 1).ToString() : null, 8192));
        });
        await fixture.Model.InitializeAsync(CancellationToken.None);
        Assert.Equal(8192, fixture.Model.Voices.Count);
        Assert.Equal(82, fixture.Api.Tokens.Count);
        var restarted = fixture.CreateModel();
        await restarted.InitializeAsync(CancellationToken.None);
        Assert.Equal(82, fixture.Api.Tokens.Count);
        Assert.Equal(8192, restarted.Voices.Count);
        restarted.VoiceSearchText = "8191";
        Assert.Equal("8191", Assert.Single(restarted.Voices).VoiceId);
    }

    [Fact]
    public async Task CacheWriteFailure_LeavesNetworkCatalogUsable()
    {
        await using var fixture = new Fixture((_, _) => Task.FromResult(new VoicePage([Voice("a", "Anna")], null, 1)));
        Directory.CreateDirectory(fixture.Root);
        await File.WriteAllTextAsync(Path.Combine(fixture.Root, "cache"), "Synthetisch gesperrtes Speicherziel");
        await fixture.Model.InitializeAsync(CancellationToken.None);
        Assert.Equal("a", Assert.Single(fixture.Model.Voices).VoiceId);
        Assert.Contains("nicht lokal gespeichert", fixture.Model.VoiceSearchStatus);
        Assert.False(fixture.Model.IsSearchingVoices);
    }

    [Fact]
    public async Task FavoritesAndComments_SurviveRestartAndCatalogRefreshWithoutEnteringPublicCache()
    {
        await using var fixture = new Fixture((_, _) => Task.FromResult(new VoicePage([Voice("a", "Anna", "news"), Voice("b", "Beate")], null, 2)));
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

    [Fact]
    public async Task CorruptFavorites_ArePreservedAndCannotBeOverwrittenAccidentally()
    {
        await using var fixture = new Fixture((_, _) => Task.FromResult(new VoicePage([Voice("a", "Anna")], null, 1)));
        Directory.CreateDirectory(fixture.Root);
        var path = Path.Combine(fixture.Root, "voice-favorites.json");
        await File.WriteAllTextAsync(path, "{defekt");
        await fixture.Model.InitializeAsync(CancellationToken.None);
        fixture.Model.SelectedVoice = fixture.Model.Voices[0];
        Assert.False(fixture.Model.CanEditFavorite);
        Assert.False(await fixture.Model.ToggleFavoriteAsync());
        Assert.Equal("{defekt", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task DirectionPagination_ReachesEveryInstructionAndAdaptsPageSize()
    {
        await using var fixture = new Fixture((_, _) => Task.FromResult(new VoicePage([], null, 0)));
        foreach (var group in fixture.Model.DirectionGroups)
        {
            fixture.Model.SelectedDirectionGroup = group;
            fixture.Model.SetDirectionLayout(4, 2);
            var tags = new List<DirectionTag>();
            do
            {
                tags.AddRange(fixture.Model.VisibleDirectionTags);
                if (!fixture.Model.CanNextDirectionPage) break;
                fixture.Model.NextDirectionPageCommand.Execute(null);
            } while (true);
            Assert.Equal(group.Tags, tags);
            fixture.Model.SetDirectionLayout(8, 3);
            Assert.NotEmpty(fixture.Model.VisibleDirectionTags);
            while (fixture.Model.CanPreviousDirectionPage) fixture.Model.PreviousDirectionPageCommand.Execute(null);
            Assert.Equal(group.Tags[0], fixture.Model.VisibleDirectionTags[0]);
        }
    }

    [Fact]
    public async Task RegenerationRequiresConfirmation_AndFailurePreservesPreviousAudioAndDuration()
    {
        await using var fixture = new Fixture((_, _) => Task.FromResult(new VoicePage([Voice("a", "Anna")], null, 1)));
        await fixture.Model.InitializeAsync(CancellationToken.None);
        fixture.Model.SelectedVoice = fixture.Model.Voices[0];
        fixture.Model.GenerationText = "Synthetischer Testtext.";
        fixture.Api.Generate = async path => { await File.WriteAllBytesAsync(path, new byte[256]); return new SpeechOutput(path); };
        await ExecuteGenerationAsync(fixture.Model);
        var previousFile = fixture.Model.PreviewFile;
        var previousBytes = await File.ReadAllBytesAsync(previousFile!);
        Assert.Equal("Dauer: 03:27", fixture.Model.AudioDurationText);
        Assert.Equal("Neu erzeugen", fixture.Model.GenerateButtonText);
        fixture.Model.GenerateCommand.Execute(null);
        Assert.Equal(1, fixture.Api.GenerationCalls);
        fixture.Model.ConfirmRegeneration = () => false;
        fixture.Model.GenerateCommand.Execute(null);
        Assert.Equal(1, fixture.Api.GenerationCalls);
        Assert.Equal(previousFile, fixture.Model.PreviewFile);
        fixture.Model.ConfirmRegeneration = () => true;
        fixture.Api.Generate = path => throw new HttpRequestException("Synthetischer Erzeugungsfehler");
        await ExecuteGenerationAsync(fixture.Model);
        Assert.Equal(2, fixture.Api.GenerationCalls);
        Assert.Equal(previousFile, fixture.Model.PreviewFile);
        Assert.Equal(previousBytes, await File.ReadAllBytesAsync(previousFile!));
        Assert.Equal("Dauer: 03:27", fixture.Model.AudioDurationText);
        Assert.True(fixture.Model.CanExport);
        Assert.Contains("fehlgeschlagen", fixture.Model.Status);
    }

    [Fact]
    public async Task ConfirmedRegeneration_UsesNewFileAndKeepsOldMaster()
    {
        await using var fixture = new Fixture((_, _) => Task.FromResult(new VoicePage([Voice("a", "Anna")], null, 1)));
        await fixture.Model.InitializeAsync(CancellationToken.None);
        fixture.Model.SelectedVoice = fixture.Model.Voices[0];
        fixture.Model.GenerationText = "Synthetischer Testtext.";
        fixture.Api.Generate = async path => { await File.WriteAllBytesAsync(path, new byte[256]); return new SpeechOutput(path); };
        await ExecuteGenerationAsync(fixture.Model);
        var previousFile = fixture.Model.PreviewFile;
        fixture.Model.ConfirmRegeneration = () => true;
        await ExecuteGenerationAsync(fixture.Model);
        Assert.NotEqual(previousFile, fixture.Model.PreviewFile);
        Assert.True(File.Exists(previousFile));
        Assert.True(fixture.Model.HasPreview);
    }

    [Fact]
    public async Task DurationFailure_DoesNotDeleteSuccessfulGeneration()
    {
        await using var fixture = new Fixture((_, _) => Task.FromResult(new VoicePage([Voice("a", "Anna")], null, 1)));
        await fixture.Model.InitializeAsync(CancellationToken.None);
        fixture.Model.SelectedVoice = fixture.Model.Voices[0];
        fixture.Model.GenerationText = "Synthetischer Testtext.";
        fixture.FailDuration = true;
        fixture.Api.Generate = async path => { await File.WriteAllBytesAsync(path, new byte[256]); return new SpeechOutput(path); };
        await ExecuteGenerationAsync(fixture.Model);
        Assert.True(fixture.Model.HasPreview);
        Assert.True(fixture.Model.CanExport);
        Assert.Equal("", fixture.Model.AudioDurationText);
        Assert.Contains("Audiodauer nicht verfügbar", fixture.Model.Status);
    }

    [Fact]
    public async Task DoubleClick_DoesNotStartSecondPaidRequest()
    {
        await using var fixture = new Fixture((_, _) => Task.FromResult(new VoicePage([Voice("a", "Anna")], null, 1)));
        await fixture.Model.InitializeAsync(CancellationToken.None);
        fixture.Model.SelectedVoice = fixture.Model.Voices[0];
        fixture.Model.GenerationText = "Synthetischer Testtext.";
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Api.Generate = async path => { await gate.Task; await File.WriteAllBytesAsync(path, new byte[256]); return new SpeechOutput(path); };
        var generation = ExecuteGenerationAsync(fixture.Model);
        Assert.True(fixture.Model.IsProcessing);
        fixture.Model.GenerateCommand.Execute(null);
        Assert.Equal(1, fixture.Api.GenerationCalls);
        gate.SetResult();
        await generation;
        Assert.Equal(1, fixture.Api.GenerationCalls);
    }

    [Theory]
    [InlineData("eleven_v4", 9999, true)]
    [InlineData("eleven_v4", 10000, true)]
    [InlineData("eleven_v4", 10001, false)]
    [InlineData("eleven_v3", 5000, true)]
    [InlineData("eleven_v3", 5001, false)]
    [InlineData("eleven_v4_turbo", 3000, true)]
    [InlineData("eleven_v4_turbo", 3001, false)]
    public async Task ModelLimits_PreserveFullInputAndSendAtMostOneRequest(string modelId, int length, bool allowed)
    {
        await using var fixture = new Fixture((_, _) => Task.FromResult(new VoicePage([Voice("a", "Anna")], null, 1)));
        await fixture.Model.InitializeAsync(CancellationToken.None);
        fixture.Model.SelectedVoice = fixture.Model.Voices[0];
        fixture.Model.SelectedModelId = modelId;
        var text = "[sings] " + new string('ä', length - 8);
        fixture.Model.GenerationText = text;
        fixture.Api.Generate = async path => { await File.WriteAllBytesAsync(path, new byte[256]); return new(path); };
        Assert.Equal(allowed, fixture.Model.CanGenerate);
        if (allowed) { await ExecuteGenerationAsync(fixture.Model); Assert.Equal(text, fixture.Api.LastGeneratedText); }
        else fixture.Model.GenerateCommand.Execute(null);
        Assert.Equal(allowed ? 1 : 0, fixture.Api.GenerationCalls);
        fixture.Model.SelectedModel = fixture.Model.Models.First(m => m.Id == "eleven_v3");
        Assert.Equal(text, fixture.Model.GenerationText);
        Assert.Equal(5000, fixture.Model.GenerationTextLimit);
        fixture.Model.SelectedModelId = "eleven_v4";
        Assert.Equal(10000, fixture.Model.GenerationTextLimit);
        Assert.Equal(text, fixture.Model.GenerationText);
    }

    private static async Task ExecuteGenerationAsync(MainViewModel model)
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(model.IsProcessing) && !model.IsProcessing) completed.TrySetResult();
        }
        model.PropertyChanged += Changed;
        try
        {
            model.GenerateCommand.Execute(null);
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally { model.PropertyChanged -= Changed; }
    }

    private static VoiceOption Voice(string id, string name, string useCase = "") => new(id, name, "", "de", "", null, "", useCase);

    private sealed class Fixture : IAsyncDisposable, IPathProvider, IApiKeyStore, IAudioExporter, IAudioDurationReader
    {
        private readonly List<MainViewModel> models = [];
        public Fixture(Func<string?, CancellationToken, Task<VoicePage>> respond)
        {
            Api = new FakeApi(respond);
            Model = CreateModel();
        }
        public MainViewModel CreateModel()
        {
            var model = new MainViewModel(this, this, Api, this, new JsonVoiceCatalogStore(this), this, new JsonVoiceFavoritesStore(this));
            models.Add(model);
            return model;
        }
        public bool FailDuration { get; set; }
        public Task<TimeSpan> ReadAsync(string path, CancellationToken cancellationToken) => FailDuration
            ? throw new FormatException("Synthetischer Metadatenfehler") : Task.FromResult(TimeSpan.FromSeconds(207));
        public MainViewModel Model { get; }
        public FakeApi Api { get; }
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "SprecherAI-VoiceTests", Guid.NewGuid().ToString("N"));
        public string Projects => Path.Combine(Root, "projects");
        public string Logs => Path.Combine(Root, "logs");
        public string Output => Path.Combine(Root, "output");
        public Task SaveAsync(string key, CancellationToken token) => Task.CompletedTask;
        public Task<string?> ReadAsync(CancellationToken token) => Task.FromResult<string?>("synthetic-key");
        public Task DeleteAsync(CancellationToken token) => Task.CompletedTask;
        public Task ExportWavAsync(string source, string destination, CancellationToken token) => throw new NotSupportedException();
        public Task ExportMp3Async(string source, string destination, CancellationToken token) => throw new NotSupportedException();
        public Task ExportFlacAsync(string source, string destination, CancellationToken token) => throw new NotSupportedException();
        public async ValueTask DisposeAsync()
        {
            foreach (var model in models)
            {
                model.CancelVoiceLoading();
                await model.FlushPreferencesAsync();
            }
            if (Directory.Exists(Root)) Directory.Delete(Root, true);
        }
    }

    private sealed class FakeApi(Func<string?, CancellationToken, Task<VoicePage>> respond) : IElevenLabsApi
    {
        public Func<string, Task<SpeechOutput>>? Generate { get; set; }
        public int GenerationCalls { get; private set; }
        public List<string?> Tokens { get; } = [];
        public List<string> Queries { get; } = [];
        public Task<VoicePage> SearchVoicesAsync(string key, string query, string? token, CancellationToken cancellation)
        {
            Tokens.Add(token);
            Queries.Add(query);
            return respond(token, cancellation);
        }
        public Task<SpeechOutput> GenerateAsync(string key, string voice, string model, string text, SpeechVoiceSettings settings,
            string path, IProgress<double>? progress, CancellationToken cancellation)
        {
            GenerationCalls++;
            LastGeneratedText = text;
            return Generate?.Invoke(path) ?? throw new NotSupportedException();
        }
        public string? LastGeneratedText { get; private set; }
    }
}
