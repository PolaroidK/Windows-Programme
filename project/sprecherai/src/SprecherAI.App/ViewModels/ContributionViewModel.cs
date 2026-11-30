using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using SprecherAI.Application;

namespace SprecherAI.App.ViewModels;

public abstract class ContributionObservable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    { if (EqualityComparer<T>.Default.Equals(field, value)) return false; field = value; Notify(name); return true; }
}

public sealed class ContributionPartEditor : ContributionObservable
{
    private ContributionPart value;
    private readonly IReadOnlyList<VoiceOption> voices;
    private SpeechRecipe? recordedSpeech;
    public ContributionPartEditor(ContributionPart value, IReadOnlyList<VoiceOption> voices, LibraryMedia? media = null)
    { this.value = value; this.voices = voices; recordedSpeech = media?.Speech; }
    private bool Update(ContributionPart next, [CallerMemberName] string? name = null)
    {
        if (value == next) return false;
        this.value = next; Notify(name); Notify(nameof(AudioLabel)); return true;
    }
    public ContributionPart Snapshot => value;
    public string Name { get => value.Name; set => Update(this.value with { Name = value }); }
    public bool HasSpeech => value.Speech is not null;
    public bool HasAudio => value.MediaId is not null;
    public string AudioLabel => !HasAudio ? "Noch keine Aufnahme" : value.Speech is not null && value.Speech != recordedSpeech
        ? "Text oder Stimme geändert · bisherige Aufnahme wird bis zur Neuerzeugung verwendet"
        : "Aufnahme vorhanden · Original bleibt erhalten";
    public double StartSeconds { get => value.StartSeconds; set => Update(this.value with { StartSeconds = value }); }
    public double? EndSeconds { get => value.EndSeconds; set => Update(this.value with { EndSeconds = value }); }
    public double GainDb { get => value.GainDb; set => Update(this.value with { GainDb = value }); }
    public double TransitionSeconds { get => value.TransitionSeconds; set => Update(this.value with { TransitionSeconds = value }); }
    public AudioTransition Transition
    {
        get => value.Transition;
        set
        {
            if (this.value.Transition == value) return;
            Update(this.value with { Transition = value, TransitionSeconds = value switch { AudioTransition.Pause => 0.25, AudioTransition.Crossfade => 0.15, _ => 0 } });
            Notify(nameof(TransitionSeconds)); Notify(nameof(HasTransitionDuration));
        }
    }
    public bool HasTransitionDuration => Transition != AudioTransition.Direct;
    public string Text { get => value.Speech?.Text ?? ""; set { if (this.value.Speech is { } speech && Update(this.value with { Speech = speech with { Text = value } })) Notify(nameof(TextLengthLabel)); } }
    public IReadOnlyList<VoiceOption> Voices => voices;
    public string? VoiceId
    {
        get => value.Speech?.VoiceId;
        set
        {
            if (this.value.Speech is { } speech && value is not null)
                Update(this.value with { Speech = speech with { VoiceId = value, VoiceName = voices.FirstOrDefault(v => v.VoiceId == value)?.Name ?? speech.VoiceName } });
        }
    }
    public string? ModelId
    {
        get => value.Speech?.ModelId;
        set { if (this.value.Speech is { } speech && value is not null && Update(this.value with { Speech = speech with { ModelId = value } })) Notify(nameof(TextLengthLabel)); }
    }
    public string TextLengthLabel
    {
        get
        {
            var limit = SpeechModel.Available.FirstOrDefault(m => m.Id == ModelId)?.MaximumCharacters ?? 0;
            return $"{Text.Length:N0} / {limit:N0} Zeichen" + (Text.Length > limit ? " · Text zu lang" : "");
        }
    }
    public double Stability { get => value.Speech?.Settings.Stability ?? 0.5; set { if (this.value.Speech is { } s) Update(this.value with { Speech = s with { Settings = s.Settings with { Stability = value } } }); } }
    public double SimilarityBoost { get => value.Speech?.Settings.SimilarityBoost ?? 0.75; set { if (this.value.Speech is { } s) Update(this.value with { Speech = s with { Settings = s.Settings with { SimilarityBoost = value } } }); } }
    public void Attach(LibraryMedia media)
    {
        recordedSpeech = media.Speech;
        value = value with { MediaId = media.Id, StartSeconds = 0, EndSeconds = null };
        Notify(nameof(HasAudio)); Notify(nameof(AudioLabel)); Notify(nameof(StartSeconds)); Notify(nameof(EndSeconds));
    }
}

public sealed class ContributionViewModel : ContributionObservable, IDisposable
{
    private readonly IMediaLibrary library;
    private readonly IContributionStore store;
    private readonly IAudioCompositionService composer;
    private readonly IContributionSpeechService speech;
    private readonly SpeechRecipe? defaultSpeech;
    private Guid id = Guid.NewGuid();
    private string name = "Neuer Beitrag";
    private string format = "MP3";
    private ContributionPartEditor? selectedPart;
    private RenderedContribution? rendered;
    private RenderedContribution? partPreview;
    private CancellationTokenSource? cancellation;
    private bool dirty;
    private bool busy;
    private string status = "Jingles bleiben in der Bibliothek. Zusammenführung und Export verbrauchen keine Credits.";
    private double progress;
    private string? previewFile;
    public event Action? StopPlaybackRequested;

    public ContributionViewModel(IMediaLibrary library, IContributionStore store, IAudioCompositionService composer,
        IContributionSpeechService speech, IReadOnlyList<VoiceOption> voices, SpeechRecipe? defaultSpeech = null)
    {
        this.library = library; this.store = store; this.composer = composer; this.speech = speech;
        this.defaultSpeech = defaultSpeech;
        Voices = voices.OrderBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    public IReadOnlyList<VoiceOption> Voices { get; }
    public IReadOnlyList<SpeechModel> Models => SpeechModel.Available;
    public IReadOnlyList<string> Formats { get; } = ["MP3", "WAV", "FLAC"];
    public ObservableCollection<LibraryMedia> Library { get; } = [];
    public ObservableCollection<ContributionProject> SavedProjects { get; } = [];
    public ObservableCollection<ContributionPartEditor> Parts { get; } = [];
    public string Name { get => name; set { if (Set(ref name, value)) Changed(); } }
    public string Format { get => format; set { if (Set(ref format, value)) Changed(); } }
    public bool IsDirty { get => dirty; private set => Set(ref dirty, value); }
    public bool IsBusy { get => busy; private set { Set(ref busy, value); Notify(nameof(CanEdit)); } }
    public bool CanEdit => !IsBusy;
    public string Status { get => status; set => Set(ref status, value); }
    public double Progress { get => progress; private set => Set(ref progress, value); }
    public ContributionPartEditor? SelectedPart { get => selectedPart; set { Set(ref selectedPart, value); } }
    public string? PreviewFile => previewFile;
    public ContributionProject Snapshot => new(id, Name, Parts.Select(p => p.Snapshot).ToArray(), Format);

    public async Task<bool> ExecuteAsync(Func<CancellationToken, Task> action)
    {
        if (IsBusy) return false;
        IsBusy = true; Progress = 0;
        using var source = new CancellationTokenSource();
        cancellation = source;
        try { await action(source.Token); return true; }
        catch (OperationCanceledException) { Status = "Abgebrochen. Vorhandene Dateien bleiben erhalten."; return false; }
        catch (System.Text.Json.JsonException) { Status = "Gespeicherte Beitrags- oder Bibliotheksdaten sind beschädigt. Die Dateien bleiben erhalten und werden nicht überschrieben."; return false; }
        catch (Exception exception) { Status = exception.Message; return false; }
        finally { cancellation = null; IsBusy = false; }
    }

    public async Task InitializeAsync(CancellationToken token)
    {
        var mediaEntries = await library.ReadAsync(token);
        var projects = await store.ReadAllAsync(token);
        Library.Clear(); SavedProjects.Clear();
        foreach (var media in mediaEntries) Library.Add(media);
        foreach (var project in projects) SavedProjects.Add(project);
    }

    public void NewProject()
    {
        ReplaceParts([]); id = Guid.NewGuid(); name = "Neuer Beitrag"; format = "MP3"; Notify(nameof(Name)); Notify(nameof(Format)); IsDirty = false; Invalidate();
    }

    public void LoadProject(ContributionProject project)
    {
        ContributionValidation.Validate(project);
        ReplaceParts(project.Parts); id = project.Id; name = project.Name; format = project.Format; Notify(nameof(Name)); Notify(nameof(Format)); IsDirty = false; Invalidate();
        Status = "Beitrag geöffnet. Fehlende Aufnahmen werden beim Vorhören gemeldet.";
    }

    private void ReplaceParts(IEnumerable<ContributionPart> parts)
    {
        foreach (var part in Parts) part.PropertyChanged -= PartChanged;
        Parts.Clear();
        foreach (var part in parts) AddCore(part);
        SelectedPart = Parts.FirstOrDefault();
    }

    private void AddCore(ContributionPart part)
    {
        var available = Voices.ToList();
        if (part.Speech is { } recipe && available.All(v => v.VoiceId != recipe.VoiceId))
            available.Add(new(recipe.VoiceId, recipe.VoiceName, "", "de", "", null));
        var editor = new ContributionPartEditor(part, available, Library.FirstOrDefault(m => m.Id == part.MediaId));
        editor.PropertyChanged += PartChanged;
        Parts.Add(editor);
        SelectedPart = editor;
    }

    public void AddSpeech()
    {
        var recipe = defaultSpeech ?? (Voices.FirstOrDefault() is { } voice
            ? new SpeechRecipe("", voice.VoiceId, voice.Name, "eleven_v4", new(0.5, 0.75)) : null);
        if (recipe is null) throw new InvalidOperationException("Bitte zuerst im Hauptfenster den Stimmenkatalog laden.");
        AddCore(new(Guid.NewGuid(), "Sprachbeitrag", Speech: recipe)); Changed();
    }

    public void AddFromLibrary(LibraryMedia media)
    { AddCore(new(Guid.NewGuid(), media.Name, media.Id, media.Speech)); Changed(); }

    public async Task ImportAsync(string path, SpeechRecipe? recipe, CancellationToken token)
    {
        Status = "Importiere und prüfe die lokale Kopie …";
        var media = await library.ImportAsync(path, System.IO.Path.GetFileNameWithoutExtension(path), recipe, token);
        if (Library.All(m => m.Id != media.Id)) Library.Add(media);
        AddFromLibrary(media);
        Status = "In der Bibliothek gespeichert. Die Originaldatei bleibt unverändert.";
    }

    public void RemoveSelected()
    {
        if (SelectedPart is not { } part) return;
        var index = Parts.IndexOf(part); part.PropertyChanged -= PartChanged; Parts.Remove(part);
        SelectedPart = Parts.ElementAtOrDefault(Math.Min(index, Parts.Count - 1)); Changed();
    }

    public void MoveSelected(int offset)
    {
        if (SelectedPart is not { } part) return;
        var index = Parts.IndexOf(part);
        if (index + offset < 0 || index + offset >= Parts.Count) return;
        Parts.Move(index, index + offset); Changed();
    }

    public async Task GenerateSelectedAsync(bool regenerationConfirmed, CancellationToken token)
    {
        var part = SelectedPart ?? throw new InvalidOperationException("Bitte einen Sprachbeitrag auswählen.");
        var recipe = part.Snapshot.Speech ?? throw new InvalidOperationException("Dieser Teil ist eine importierte Aufnahme.");
        if (part.HasAudio && !regenerationConfirmed) return;
        Status = "Erzeuge nur den gewählten Teil über ElevenLabs …";
        var media = await speech.GenerateAsync(part.Name, recipe, new Progress<double>(p => Progress = p * 100), token);
        if (Library.All(m => m.Id != media.Id)) Library.Add(media);
        part.Attach(media);
        Status = "Neue Aufnahme gespeichert. Andere Teile und frühere Aufnahmen bleiben erhalten.";
    }

    public async Task SaveAsync(CancellationToken token)
    {
        var project = Snapshot;
        await store.SaveAsync(project, token);
        var previous = SavedProjects.FirstOrDefault(p => p.Id == project.Id);
        if (previous is not null) SavedProjects.Remove(previous);
        SavedProjects.Add(project); IsDirty = false; Status = "Beitrag lokal gespeichert.";
    }

    public async Task PreviewAsync(bool selectedOnly, CancellationToken token)
    {
        StopPlaybackRequested?.Invoke(); previewFile = null;
        partPreview?.Dispose(); partPreview = null;
        Status = "Bereite die gemeinsame Audiodatei vor …";
        var project = Snapshot;
        if (selectedOnly)
        {
            var part = SelectedPart?.Snapshot ?? throw new InvalidOperationException("Bitte einen Teil auswählen.");
            project = project with { Parts = [part with { Transition = AudioTransition.Direct, TransitionSeconds = 0 }] };
            partPreview = await composer.RenderAsync(project, Format, new Progress<double>(p => Progress = p * 100), token);
            previewFile = partPreview.FilePath;
            Status = $"Teil bereit · {partPreview.DurationSeconds:0.00} Sekunden.";
        }
        else
        {
            rendered ??= await composer.RenderAsync(project, Format, new Progress<double>(p => Progress = p * 100), token);
            previewFile = rendered.FilePath;
            Status = $"Beitrag bereit · {rendered.DurationSeconds:0.00} Sekunden. Export verwendet genau diese Datei.";
        }
    }

    public async Task ExportAsync(string destination, CancellationToken token)
    {
        if (rendered is null) await PreviewAsync(false, token);
        await composer.ExportAsync(rendered!, destination, token);
        Status = $"Beitrag exportiert: {System.IO.Path.GetFileName(destination)}";
    }

    private void PartChanged(object? sender, PropertyChangedEventArgs args) => Changed();
    private void Changed() { IsDirty = true; Invalidate(); }
    private void Invalidate()
    {
        StopPlaybackRequested?.Invoke(); previewFile = null;
        rendered?.Dispose(); rendered = null; partPreview?.Dispose(); partPreview = null;
    }
    public void Cancel() => cancellation?.Cancel();
    public void Dispose() { Cancel(); Invalidate(); foreach (var part in Parts) part.PropertyChanged -= PartChanged; }
}
