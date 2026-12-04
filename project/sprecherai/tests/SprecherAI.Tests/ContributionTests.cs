using System.Text.Json;
using NAudio.Wave;
using OneAudio;
using SprecherAI.Application;
using SprecherAI.App.ViewModels;
using SprecherAI.Infrastructure;

namespace SprecherAI.Tests;

public sealed class ContributionTests : IDisposable, IPathProvider
{
    public string Root { get; } = TestOrdner.Neu("SprecherAI Beiträge Ä");
    public string Projects => Path.Combine(Root, "projects");
    public string Logs => Path.Combine(Root, "logs");
    public string Output => Path.Combine(Root, "output");
    private JsonMediaLibrary Library => new(this);
    private static SpeechRecipe Recipe(string text = "Synthetischer Nachrichtentext") => new(text, "voice", "Beispielstimme", "eleven_v4", new(0.5, 0.75));
    public ContributionTests() => Directory.CreateDirectory(Root);

    private string Tone(string name, int rate = 44100, int channels = 1, double seconds = 1, double amplitude = 0.05, int frequency = 440, bool peak = false)
    {
        var path = Path.Combine(Root, name + ".wav");
        using var writer = new WaveFileWriter(path, new WaveFormat(rate, 16, channels));
        var samples = new float[rate * channels / 10];
        for (var offset = 0; offset < rate * seconds;)
        {
            var count = (int)Math.Min(samples.Length / channels, rate * seconds - offset);
            for (var i = 0; i < count; i++)
            {
                var sample = amplitude * Math.Sin(2 * Math.PI * frequency * (offset + i) / rate);
                if (peak && offset + i is > 44000 and < 44100) sample = 0.95 * Math.Sin(2 * Math.PI * 1100 * (offset + i) / rate);
                for (var ch = 0; ch < channels; ch++) samples[i * channels + ch] = (float)sample;
            }
            writer.WriteSamples(samples, 0, count * channels); offset += count;
        }
        return path;
    }

    private static ContributionPart Part(LibraryMedia media, AudioTransition transition = AudioTransition.Direct, double duration = 0) =>
        new(Guid.NewGuid(), media.Name, media.Id, media.Speech, Transition: transition, TransitionSeconds: duration);
    private static ContributionProject Project(params ContributionPart[] parts) => new(Guid.NewGuid(), "Nachrichten mit Intro und Outro", parts);
    private WindowsAudioCompositionService Composer(IMediaLibrary? library = null, IAudioExporter? exporter = null) => new(this, library ?? Library, exporter ?? new WindowsAudioExporter());

    [Fact(DisplayName = "Importierte Medien überstehen gelöschte Originale und Neustart und werden nicht doppelt abgelegt")]
    [Trait("Category", "Funktion:beitraege")]
    public async Task Import_SurvivesDeletedOriginalAndRestart_AndDeduplicates()
    {
        var source = Tone("Jingle", rate: 48000, channels: 2);
        var bytes = await File.ReadAllBytesAsync(source);
        var library = Library;
        var media = await library.ImportAsync(source, "Mein Intro", null, CancellationToken.None);
        var duplicate = await library.ImportAsync(source, "Noch einmal", null, CancellationToken.None);
        Assert.Equal(media.Id, duplicate.Id);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(source));
        File.Delete(source);
        var restarted = Library;
        Assert.Equal(media, Assert.Single(await restarted.ReadAsync(CancellationToken.None)));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(restarted.ResolvePath(media)));
        var project = Project(Part(media), Part(media));
        using var rendered = await Composer(restarted).RenderAsync(project, "wav", null, CancellationToken.None);
        foreach (var name in new[] { "Erster Export.wav", "Zweiter Export.wav" })
        {
            var destination = Path.Combine(Output, name);
            await Composer(restarted).ExportAsync(rendered, destination, CancellationToken.None);
            Assert.Equal(await File.ReadAllBytesAsync(rendered.FilePath), await File.ReadAllBytesAsync(destination));
        }
        Assert.Equal(bytes, await File.ReadAllBytesAsync(restarted.ResolvePath(media)));
    }

    [Fact(DisplayName = "Ein gespeicherter Beitrag bewahrt Rezepte, Schnitte, Format und gemeinsam genutzte Medien")]
    [Trait("Category", "Funktion:beitraege")]
    public async Task Project_RoundTripPreservesRecipesCutsAndSharedMedia()
    {
        var media = await Library.ImportAsync(Tone("Intro"), "Intro", Recipe(), CancellationToken.None);
        var part = Part(media, AudioTransition.Pause, .25) with { StartSeconds = .1, EndSeconds = .8, GainDb = -4 };
        var project = Project(part, Part(media)) with { Format = "FLAC" };
        var store = new JsonContributionStore(this);
        await store.SaveAsync(project, CancellationToken.None);
        var saved = Assert.Single(await new JsonContributionStore(this).ReadAllAsync(CancellationToken.None));
        Assert.Equal(project.Id, saved.Id); Assert.Equal(project.Name, saved.Name); Assert.Equal(project.Parts, saved.Parts);
        Assert.Equal("FLAC", saved.Format);
        var voices = new[] { new VoiceOption("voice", "Beispielstimme", "", "de", "", null) };
        using var model = new ContributionViewModel(Library, store, Composer(), new ContributionSpeechService(this, new FakeApi(), new FakeApi(), Library), voices);
        await model.InitializeAsync(CancellationToken.None); model.LoadProject(saved); model.RemoveSelected();
        Assert.Equal("FLAC", model.Format);
        await model.SaveAsync(CancellationToken.None);
        Assert.Single(Assert.Single(await store.ReadAllAsync(CancellationToken.None)).Parts);
        Assert.Single(await Library.ReadAsync(CancellationToken.None));
        Assert.True(File.Exists(Library.ResolvePath(media)));
    }

    [Fact(DisplayName = "Beschädigte Bibliotheks- und Beitragsdateien werden nie überschrieben")]
    [Trait("Category", "Funktion:beitraege")]
    public async Task CorruptIndexesAndProjectsAreNeverOverwritten()
    {
        var library = Library;
        var source = Tone("Quelle");
        await library.ImportAsync(source, "Intro", null, CancellationToken.None);
        var index = Path.Combine(Root, "media-library", "index.json");
        await File.WriteAllTextAsync(index, "beschädigt");
        await Assert.ThrowsAsync<JsonException>(() => library.ImportAsync(source, "Neu", null, CancellationToken.None));
        Assert.Equal("beschädigt", await File.ReadAllTextAsync(index));
        var store = new JsonContributionStore(this); var project = Project();
        await store.SaveAsync(project, CancellationToken.None);
        var file = Path.Combine(Projects, "contributions", project.Id.ToString("N") + ".json");
        await File.WriteAllTextAsync(file, "beschädigt");
        await Assert.ThrowsAsync<JsonException>(() => store.SaveAsync(project with { Name = "Neu" }, CancellationToken.None));
        Assert.Equal("beschädigt", await File.ReadAllTextAsync(file));
    }

    [Theory(DisplayName = "Die Montage wandelt gemischte Quellen um und setzt Übergänge samplegenau")]
    [Trait("Category", "Funktion:beitraege")]
    [InlineData(AudioTransition.Direct, 0, 2)]
    [InlineData(AudioTransition.Pause, .25, 2.25)]
    [InlineData(AudioTransition.Crossfade, .15, 1.85)]
    public async Task Montage_ConvertsMixedSourcesAndUsesSampleAccurateTransitions(AudioTransition transition, double duration, double expected)
    {
        var library = Library;
        var first = await library.ImportAsync(Tone("Intro", 22050, 1), "Intro", null, CancellationToken.None);
        var second = await library.ImportAsync(Tone("Nachrichten", 48000, 2, frequency: 880), "Nachrichten", null, CancellationToken.None);
        using var rendered = await Composer(library).RenderAsync(Project(Part(first, transition, duration), Part(second)), "wav", null, CancellationToken.None);
        var clip = Audio.Load(rendered.FilePath);
        Assert.Equal(44100, clip.Format.SampleRate); Assert.Equal(2, clip.Format.Channels);
        Assert.InRange(Math.Abs(rendered.DurationSeconds - expected), 0, 1d / 44100);
        Assert.True(Projection(clip, .4, 440) > Projection(clip, .4, 880) * 10);
        Assert.True(Projection(clip, expected - .4, 880) > Projection(clip, expected - .4, 440) * 10);
        if (transition == AudioTransition.Direct)
        {
            Assert.InRange(Math.Abs(clip.Samples.Span[44100 * 2]), 0, 0.0001f);
            Assert.InRange(Math.Abs(clip.Samples.Span[(44100 - 1) * 2]), 0, 0.0001f);
        }
        if (transition == AudioTransition.Pause)
            Assert.All(clip.Samples.Slice(44100 * 2, 11025 * 2).ToArray(), sample => Assert.Equal(0, sample));
    }

    private static double Projection(AudioClip clip, double seconds, int frequency)
    {
        double sin = 0, cos = 0;
        var offset = (int)(seconds * 44100);
        for (var i = 0; i < 4410; i++)
        {
            var sample = clip.Samples.Span[(offset + i) * 2];
            sin += sample * Math.Sin(2 * Math.PI * frequency * i / 44100);
            cos += sample * Math.Cos(2 * Math.PI * frequency * i / 44100);
        }
        return Math.Sqrt(sin * sin + cos * cos);
    }

    [Theory(DisplayName = "Fertige Formate sind abspielbar, spitzenpegelgeschützt und werden bytegleich exportiert")]
    [Trait("Category", "Funktion:beitraege")]
    [InlineData("wav")]
    [InlineData("flac")]
    [InlineData("mp3")]
    public async Task FinishedFormats_ArePlayablePeakProtectedAndByteIdenticalOnExport(string format)
    {
        var library = Library;
        var source = Tone("Spitzen", seconds: 4, amplitude: .005, peak: true);
        var original = await File.ReadAllBytesAsync(source);
        var media = await library.ImportAsync(source, "Spitzen", null, CancellationToken.None);
        using var rendered = await Composer(library).RenderAsync(Project(Part(media) with { GainDb = 12 }), format, null, CancellationToken.None);
        var analysis = Audio.Measure(rendered.FilePath);
        Assert.InRange(analysis.TruePeakDbtp, -20, -0.999);
        Assert.InRange(rendered.DurationSeconds, 3.95, 4.1);
        var destination = Path.Combine(Output, "Fertig." + format);
        await Composer().ExportAsync(rendered, destination, CancellationToken.None);
        Assert.Equal(await File.ReadAllBytesAsync(rendered.FilePath), await File.ReadAllBytesAsync(destination));
        Assert.Equal(original, await File.ReadAllBytesAsync(source));
        Assert.Equal(original, await File.ReadAllBytesAsync(library.ResolvePath(media)));
        var imported = await library.ImportAsync(destination, "Externes Format", null, CancellationToken.None);
        Assert.InRange(imported.DurationSeconds, 3.95, 4.1);
        Assert.Equal(await File.ReadAllBytesAsync(destination), await File.ReadAllBytesAsync(library.ResolvePath(imported)));
    }

    [Fact(DisplayName = "Lautheitsausgleich und manuelle Korrektur bewahren die relativen Pegel")]
    [Trait("Category", "Funktion:beitraege")]
    public async Task LoudnessMatchingAndManualCorrection_PreserveRelativeLevels()
    {
        var library = Library;
        var quiet = await library.ImportAsync(Tone("Leise", seconds: 4, amplitude: .005), "Leise", null, CancellationToken.None);
        var loud = await library.ImportAsync(Tone("Laut", seconds: 4, amplitude: .4), "Laut", null, CancellationToken.None);
        using var equal = await Composer(library).RenderAsync(Project(Part(quiet), Part(loud)), "wav", null, CancellationToken.None);
        var samples = Audio.Load(equal.FilePath);
        var first = Audio.Measure(new AudioClip(samples.Format, samples.Samples[..(44100 * 2 * 4)].ToArray())).IntegratedLufs;
        var second = Audio.Measure(new AudioClip(samples.Format, samples.Samples[(44100 * 2 * 4)..].ToArray())).IntegratedLufs;
        Assert.InRange(Math.Abs(first - second), 0, .15);
        Assert.InRange(first, -18.15, -17.85);
        using var corrected = await Composer(library).RenderAsync(Project(Part(quiet), Part(loud) with { GainDb = -6 }), "wav", null, CancellationToken.None);
        samples = Audio.Load(corrected.FilePath);
        var reduced = Audio.Measure(new AudioClip(samples.Format, samples.Samples[(44100 * 2 * 4)..].ToArray())).IntegratedLufs;
        Assert.InRange(first - reduced, 5.85, 6.15);
    }

    [Fact(DisplayName = "Stille und Schnitte erfinden kein Audio und verändern das Original nicht")]
    [Trait("Category", "Funktion:beitraege")]
    public async Task SilenceAndCuts_DoNotInventAudioOrChangeOriginal()
    {
        var library = Library;
        var silence = await library.ImportAsync(Tone("Stille", seconds: 2, amplitude: 0), "Stille", null, CancellationToken.None);
        var part = Part(silence) with { StartSeconds = .25, EndSeconds = 1.25 };
        using var rendered = await Composer(library).RenderAsync(Project(part), "wav", null, CancellationToken.None);
        Assert.Equal(1, rendered.DurationSeconds);
        Assert.Equal(double.NegativeInfinity, Audio.Measure(rendered.FilePath).TruePeakDbtp);
    }

    [Fact(DisplayName = "Ungültige Quellen, Schnitte und Überlappungen schlagen fehl und hinterlassen keine Arbeitsdateien")]
    [Trait("Category", "Funktion:beitraege")]
    public async Task InvalidSourcesCutsAndOverlapsFailAndCleanWorkFiles()
    {
        var library = Library;
        var invalid = Path.Combine(Root, "Kaputt.mp3"); await File.WriteAllTextAsync(invalid, "kein Audio");
        await Assert.ThrowsAnyAsync<Exception>(() => library.ImportAsync(invalid, "Kaputt", null, CancellationToken.None));
        Assert.Empty(await library.ReadAsync(CancellationToken.None));
        var media = await library.ImportAsync(Tone("Intro"), "Intro", null, CancellationToken.None);
        var composer = Composer(library);
        foreach (var project in new[] {
            Project(Part(media) with { EndSeconds = 2 }),
            Project(Part(media, AudioTransition.Crossfade, 2), Part(media)),
            Project(Part(media, AudioTransition.Crossfade, .6), Part(media, AudioTransition.Crossfade, .6), Part(media)),
            Project(Part(media) with { MediaId = Guid.NewGuid() }) })
            await Assert.ThrowsAsync<InvalidDataException>(() => composer.RenderAsync(project, "wav", null, CancellationToken.None));
        File.Delete(library.ResolvePath(media));
        await Assert.ThrowsAnyAsync<IOException>(() => composer.RenderAsync(Project(Part(media)), "wav", null, CancellationToken.None));
        Assert.Empty(Directory.EnumerateDirectories(Path.Combine(Root, "cache", "contributions")));
    }

    [Fact(DisplayName = "Gesperrte und abgebrochene Exporte erhalten das Ziel und schützen die Bibliothek")]
    [Trait("Category", "Funktion:beitraege")]
    public async Task LockedAndCancelledExportsPreserveDestination_AndProtectLibrary()
    {
        var library = Library;
        var media = await library.ImportAsync(Tone("Intro"), "Intro", null, CancellationToken.None);
        using var rendered = await Composer(library).RenderAsync(Project(Part(media)), "wav", null, CancellationToken.None);
        var target = Path.Combine(Root, "Vorhanden.wav"); await File.WriteAllTextAsync(target, "behalten");
        using (var locked = new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Composer().ExportAsync(rendered, target, CancellationToken.None));
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Composer().ExportAsync(rendered, target, cancellation.Token));
        Assert.Equal("behalten", await File.ReadAllTextAsync(target));
        await Assert.ThrowsAsync<IOException>(() => Composer().ExportAsync(rendered, library.ResolvePath(media), CancellationToken.None));
        Assert.Empty(Directory.EnumerateFiles(Root, "*.tmp"));
    }

    [Fact(DisplayName = "Fehlgeschlagene und abgebrochene Montagen räumen Zwischendateien weg")]
    [Trait("Category", "Funktion:beitraege")]
    public async Task FailedRenderAndCancellation_CleanTemporaryFiles()
    {
        var library = Library;
        var media = await library.ImportAsync(Tone("Intro"), "Intro", null, CancellationToken.None);
        var exporter = new FailingExporter();
        await Assert.ThrowsAsync<IOException>(() => Composer(library, exporter).RenderAsync(Project(Part(media)), "wav", null, CancellationToken.None));
        using var cancellation = new CancellationTokenSource();
        var progress = new InlineProgress(_ => cancellation.Cancel());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Composer(library).RenderAsync(Project(Part(media)), "wav", progress, cancellation.Token));
        Assert.Empty(Directory.EnumerateDirectories(Path.Combine(Root, "cache", "contributions")));
        Assert.True(File.Exists(library.ResolvePath(media)));
    }

    [Fact(DisplayName = "Die Beitragserzeugung hält Grenzen ein und ersetzt nur auf ausdrücklichen Wunsch den gewählten Teil")]
    [Trait("Category", "Funktion:beitraege")]
    public async Task Generation_EnforcesLimitsAndOnlyReplacesSelectedPart_WhenExplicitlyRequested()
    {
        var api = new FakeApi(); var library = Library;
        var generation = new ContributionSpeechService(this, api, api, library);
        await Assert.ThrowsAsync<InvalidDataException>(() => generation.GenerateAsync("Zu lang", Recipe(new string('a', 10001)), null, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => generation.GenerateAsync("", Recipe(), null, CancellationToken.None));
        Assert.Equal(0, api.Requests); Assert.Equal(0, api.KeyReads);
        using var model = new ContributionViewModel(library, new JsonContributionStore(this), Composer(library), generation,
            [new("voice", "Beispielstimme", "", "de", "", null)], Recipe(new string('a', 10000)));
        await model.InitializeAsync(CancellationToken.None);
        model.AddSpeech(); await model.GenerateSelectedAsync(false, CancellationToken.None);
        var firstId = model.SelectedPart!.Snapshot.MediaId;
        var firstPath = library.ResolvePath(Assert.Single(model.Library)); var firstBytes = await File.ReadAllBytesAsync(firstPath);
        model.AddSpeech(); model.SelectedPart!.Text = "Anderer Text";
        await model.GenerateSelectedAsync(false, CancellationToken.None);
        Assert.Equal(firstId, model.Parts[0].Snapshot.MediaId); Assert.Equal(2, api.Requests);
        await model.GenerateSelectedAsync(false, CancellationToken.None); Assert.Equal(2, api.Requests);
        var previous = model.SelectedPart.Snapshot.MediaId;
        api.Fail = true;
        await Assert.ThrowsAsync<IOException>(() => model.GenerateSelectedAsync(true, CancellationToken.None));
        Assert.Equal(previous, model.SelectedPart.Snapshot.MediaId); Assert.Equal(firstBytes, await File.ReadAllBytesAsync(firstPath));
        api.Fail = false;
        await model.GenerateSelectedAsync(true, CancellationToken.None);
        Assert.NotEqual(previous, model.SelectedPart.Snapshot.MediaId);
        Assert.True(File.Exists(firstPath));
        var requests = api.Requests;
        model.Format = "WAV";
        await model.PreviewAsync(false, CancellationToken.None);
        await model.ExportAsync(Path.Combine(Output, "Beitrag.wav"), CancellationToken.None);
        await model.SaveAsync(CancellationToken.None);
        Assert.Equal(requests, api.Requests);
    }

    [Fact(DisplayName = "Ein laufender Vorgang verhindert einen Doppelstart und lässt sich abbrechen")]
    [Trait("Category", "Funktion:beitraege")]
    public async Task BusyOperationRejectsDoubleStartAndCanBeCancelled()
    {
        using var model = new ContributionViewModel(Library, new JsonContributionStore(this), Composer(), new ContributionSpeechService(this, new FakeApi(), new FakeApi(), Library), []);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = model.ExecuteAsync(async token => { started.SetResult(); await Task.Delay(Timeout.Infinite, token); });
        await started.Task;
        Assert.False(await model.ExecuteAsync(_ => throw new Exception("Darf nicht starten")));
        model.Cancel(); Assert.False(await pending); Assert.False(model.IsBusy);
    }

    private sealed class InlineProgress(Action<double> action) : IProgress<double> { public void Report(double value) => action(value); }
    private sealed class FailingExporter : IAudioExporter
    {
        public Task ExportWavAsync(string a, string b, CancellationToken token) => throw new IOException("Simulierter fehlender Speicherplatz");
        public Task ExportMp3Async(string a, string b, CancellationToken token) => ExportWavAsync(a, b, token);
        public Task ExportFlacAsync(string a, string b, CancellationToken token) => ExportWavAsync(a, b, token);
    }
    private sealed class FakeApi : IApiKeyStore, IElevenLabsApi
    {
        public int Requests { get; private set; } public int KeyReads { get; private set; } public bool Fail { get; set; }
        public Task<string?> ReadAsync(CancellationToken token) { KeyReads++; return Task.FromResult<string?>("synthetischer-schlüssel"); }
        public Task SaveAsync(string key, CancellationToken token) => Task.CompletedTask;
        public Task DeleteAsync(CancellationToken token) => Task.CompletedTask;
        public Task<VoicePage> SearchVoicesAsync(string key, string query, string? page, CancellationToken token) => throw new NotSupportedException();
        public Task<SpeechOutput> GenerateAsync(string key, string voice, string model, string text, SpeechVoiceSettings settings, string output, IProgress<double>? progress, CancellationToken token)
        {
            Requests++;
            if (Fail) throw new IOException("Simulierter API-Fehler");
            var path = Path.ChangeExtension(output, ".wav");
            using var writer = new WaveFileWriter(path, new WaveFormat(44100, 16, 1));
            for (var i = 0; i < 44100; i++) writer.WriteSample((float)(.05 * Math.Sin(2 * Math.PI * (440 + Requests * 100) * i / 44100)));
            return Task.FromResult(new SpeechOutput(path));
        }
    }

    public void Dispose() { if (Directory.Exists(Root)) Directory.Delete(Root, true); }
}
