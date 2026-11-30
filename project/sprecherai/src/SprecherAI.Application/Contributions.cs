namespace SprecherAI.Application;

public enum AudioTransition { Direct, Pause, Crossfade }

public sealed record SpeechRecipe(string Text, string VoiceId, string VoiceName, string ModelId, SpeechVoiceSettings Settings);

public sealed record LibraryMedia(Guid Id, string Name, string FileName, string Sha256, double DurationSeconds, SpeechRecipe? Speech = null);

public sealed record ContributionPart(Guid Id, string Name, Guid? MediaId = null, SpeechRecipe? Speech = null,
    double StartSeconds = 0, double? EndSeconds = null, double GainDb = 0,
    AudioTransition Transition = AudioTransition.Direct, double TransitionSeconds = 0);

public sealed record ContributionProject(Guid Id, string Name, IReadOnlyList<ContributionPart> Parts, string Format = "MP3");

public interface IMediaLibrary
{
    Task<IReadOnlyList<LibraryMedia>> ReadAsync(CancellationToken cancellationToken);
    Task<LibraryMedia> ImportAsync(string sourcePath, string name, SpeechRecipe? speech, CancellationToken cancellationToken);
    string ResolvePath(LibraryMedia media);
}

public interface IContributionStore
{
    Task<IReadOnlyList<ContributionProject>> ReadAllAsync(CancellationToken cancellationToken);
    Task SaveAsync(ContributionProject project, CancellationToken cancellationToken);
}

public interface IContributionSpeechService
{
    Task<LibraryMedia> GenerateAsync(string name, SpeechRecipe speech, IProgress<double>? progress, CancellationToken cancellationToken);
}

public sealed class RenderedContribution(string filePath, double durationSeconds, Action cleanup) : IDisposable
{
    private int disposed;
    public string FilePath { get; } = filePath;
    public double DurationSeconds { get; } = durationSeconds;
    public void Dispose() { if (Interlocked.Exchange(ref disposed, 1) == 0) cleanup(); }
}

public interface IAudioCompositionService
{
    Task<RenderedContribution> RenderAsync(ContributionProject project, string format, IProgress<double>? progress, CancellationToken cancellationToken);
    Task ExportAsync(RenderedContribution rendered, string destinationPath, CancellationToken cancellationToken);
}

public static class ContributionValidation
{
    public static void Validate(ContributionProject project)
    {
        if (project.Id == Guid.Empty || string.IsNullOrWhiteSpace(project.Name) || project.Name.Length > 200 || project.Format is not ("MP3" or "WAV" or "FLAC") ||
            project.Parts is null || project.Parts.Count > 10000 || project.Parts.Select(p => p?.Id).Distinct().Count() != project.Parts.Count)
            throw new InvalidDataException("Der Beitrag ist ungültig.");
        foreach (var part in project.Parts)
        {
            if (part is null || part.Id == Guid.Empty || string.IsNullOrWhiteSpace(part.Name) || part.Name.Length > 200 ||
                part.MediaId == Guid.Empty || !double.IsFinite(part.StartSeconds) || part.StartSeconds < 0 ||
                part.EndSeconds is double end && (!double.IsFinite(end) || end <= part.StartSeconds) ||
                !double.IsFinite(part.GainDb) || part.GainDb is < -60 or > 24 || !Enum.IsDefined(part.Transition) ||
                !double.IsFinite(part.TransitionSeconds) || part.TransitionSeconds is < 0 or > 60)
                throw new InvalidDataException("Ein Beitragsteil enthält ungültige Schnitt- oder Übergangseinstellungen.");
            if (part.Speech is { } speech) Validate(speech);
        }
    }

    public static void Validate(SpeechRecipe speech)
    {
        if (speech.Text is null || speech.Text.Length > 1000000 || string.IsNullOrWhiteSpace(speech.VoiceId) ||
            speech.VoiceId.Length > 256 || string.IsNullOrWhiteSpace(speech.VoiceName) || speech.VoiceName.Length > 500 ||
            string.IsNullOrWhiteSpace(speech.ModelId) || speech.ModelId.Length > 256 || speech.Settings is null ||
            !double.IsFinite(speech.Settings.Stability) || speech.Settings.Stability is < 0 or > 1 ||
            !double.IsFinite(speech.Settings.SimilarityBoost) || speech.Settings.SimilarityBoost is < 0 or > 1)
            throw new InvalidDataException("Die gespeicherten Spracheinstellungen sind ungültig.");
    }
}
