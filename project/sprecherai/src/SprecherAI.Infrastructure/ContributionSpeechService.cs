using SprecherAI.Application;

namespace SprecherAI.Infrastructure;

public sealed class ContributionSpeechService(IPathProvider paths, IApiKeyStore keys, IElevenLabsApi api, IMediaLibrary library) : IContributionSpeechService
{
    public async Task<LibraryMedia> GenerateAsync(string name, SpeechRecipe speech, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200) throw new ArgumentException("Bitte zuerst einen gültigen Namen für den Teil eingeben.");
        ContributionValidation.Validate(speech);
        var model = SpeechModel.Available.FirstOrDefault(m => m.Id == speech.ModelId);
        if (model is null || string.IsNullOrWhiteSpace(speech.Text) || speech.Text.Length > model.MaximumCharacters)
            throw new InvalidDataException($"Der Text passt nicht zum gewählten Modell (höchstens {model?.MaximumCharacters ?? 0:N0} Zeichen).");
        var key = await keys.ReadAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("Bitte zuerst im Hauptfenster einen ElevenLabs-API-Schlüssel hinterlegen.");
        var directory = Path.Combine(paths.Root, "cache", "speech", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var output = await api.GenerateAsync(key, speech.VoiceId, speech.ModelId, speech.Text, speech.Settings,
                Path.Combine(directory, "take.mp3"), progress, cancellationToken);
            return await library.ImportAsync(output.FilePath, name, speech, cancellationToken);
        }
        finally { Directory.Delete(directory, true); }
    }
}
