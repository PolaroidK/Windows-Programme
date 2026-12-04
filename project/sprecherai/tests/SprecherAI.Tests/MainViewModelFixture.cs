using System.ComponentModel;
using System.Windows.Input;
using SprecherAI.App.ViewModels;
using SprecherAI.Application;
using SprecherAI.Infrastructure;

namespace SprecherAI.Tests;

/// <summary>
/// Hauptfenster-Modell mit eigenem Profilordner, synthetischem Schlüssel und simulierter ElevenLabs-Gegenstelle.
/// <see cref="CreateModel"/> erzeugt ein weiteres Modell auf demselben Profil und bildet so einen Neustart nach.
/// </summary>
internal sealed class MainViewModelFixture : IAsyncDisposable, IPathProvider, IApiKeyStore, IAudioExporter, IAudioDurationReader
{
    private readonly List<MainViewModel> models = [];

    public MainViewModelFixture(Func<string?, CancellationToken, Task<VoicePage>> respond)
    {
        Api = new FakeElevenLabsApi(respond);
        Model = CreateModel();
    }

    public MainViewModel Model { get; }
    public FakeElevenLabsApi Api { get; }
    public bool FailDuration { get; set; }
    public string Root { get; } = TestOrdner.Neu("Hauptfenster");
    public string Projects => Path.Combine(Root, "projects");
    public string Logs => Path.Combine(Root, "logs");
    public string Output => Path.Combine(Root, "output");

    public MainViewModel CreateModel()
    {
        var model = new MainViewModel(this, this, Api, this, new JsonVoiceCatalogStore(this), this, new JsonVoiceFavoritesStore(this));
        models.Add(model);
        return model;
    }

    public static VoiceOption Voice(string id, string name, string useCase = "") => new(id, name, "", "de", "", null, "", useCase);

    /// <summary>Antwort der simulierten Erzeugung: eine synthetische Audiodatei.</summary>
    public static async Task<SpeechOutput> WriteSyntheticAudio(string path)
    {
        await File.WriteAllBytesAsync(path, new byte[256]);
        return new SpeechOutput(path);
    }

    /// <summary>Führt einen Ladebefehl aus und wartet, bis die Stimmensuche beendet ist.</summary>
    public static async Task ExecuteLoadAsync(MainViewModel model, ICommand command)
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

    /// <summary>Startet eine Erzeugung und wartet, bis die Verarbeitung beendet ist.</summary>
    public static async Task ExecuteGenerationAsync(MainViewModel model)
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

    public Task<TimeSpan> ReadAsync(string path, CancellationToken cancellationToken) => FailDuration
        ? throw new FormatException("Synthetischer Metadatenfehler") : Task.FromResult(TimeSpan.FromSeconds(207));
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

/// <summary>Simulierte ElevenLabs-Gegenstelle; sendet nichts ins Netz und verbraucht keine Credits.</summary>
internal sealed class FakeElevenLabsApi(Func<string?, CancellationToken, Task<VoicePage>> respond) : IElevenLabsApi
{
    public Func<string, Task<SpeechOutput>>? Generate { get; set; }
    public int GenerationCalls { get; private set; }
    public string? LastGeneratedText { get; private set; }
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
}
