using SprecherAI.Domain;
using System.Text.Json.Serialization;

namespace SprecherAI.Application;

public sealed record VoiceOption(string VoiceId, string Name, string Category, string Language, string Accent, string? PreviewUrl, string Description = "", string UseCase = "",
    [property: JsonIgnore] bool IsFavorite = false, [property: JsonIgnore] string FavoriteComment = "")
{
    [JsonIgnore]
    public string FavoriteMarker => IsFavorite ? "★" : string.Empty;

    [JsonIgnore]
    public string HoverText => string.IsNullOrWhiteSpace(FavoriteComment) ? DisplayName : $"{DisplayName}\n{FavoriteComment}";
    private static readonly (string English, string German)[] TraitTerms =
    [
        ("warm", "warm"), ("expressive", "ausdrucksstark"), ("dynamic", "dynamisch"),
        ("direct", "direkt"), ("clear", "klar"), ("motivating", "motivierend"),
        ("understandable", "verständlich"), ("young", "jung"), ("casual", "locker"),
        ("professional", "professionell"), ("calm", "ruhig"), ("friendly", "freundlich"),
        ("energetic", "energiegeladen"), ("confident", "selbstbewusst"), ("natural", "natürlich"),
        ("mature", "reif"), ("feminine", "feminin"), ("female", "weiblich"),
        ("smooth", "weich"), ("elegant", "elegant"), ("captivating", "fesselnd"),
        ("seductive", "verführerisch"), ("neutral", "neutral"), ("gentle", "sanft"),
        ("deep", "tief"), ("soft", "sanft"), ("authoritative", "souverän"),
        ("versatile", "vielseitig"), ("authentic", "authentisch"), ("narrative", "erzählerisch")
    ];

    [JsonIgnore]
    public string DisplayName
    {
        get
        {
            var separator = Name.IndexOf(" - ", StringComparison.Ordinal);
            var baseName = separator > 0 ? Name[..separator].Trim() : Name;
            var purposes = VoiceCatalog.FindPurposeNames(this);
            return purposes.Count == 0 ? baseName : $"{baseName} ({string.Join(" & ", purposes)})";
        }
    }

    [JsonIgnore]
    public string DisplayDescription
    {
        get
        {
            var normalized = Description.Trim();
            if (normalized.Equals("Young non-professional casual speaker.", StringComparison.OrdinalIgnoreCase))
                return "Jung - locker - direkt";
            if (normalized.StartsWith("Understandable, clear, and motivating.", StringComparison.OrdinalIgnoreCase))
                return "Klar - motivierend";
            if (normalized.StartsWith("Clear, warm, mature German female voice.", StringComparison.OrdinalIgnoreCase))
                return "Warm - ausdrucksstark";

            var source = $"{Name} {Description}";
            var traits = TraitTerms
                .Where(term => source.Contains(term.English, StringComparison.OrdinalIgnoreCase))
                .Select(term => term.German)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(3)
                .ToArray();
            if (traits.Length > 0)
                return char.ToUpperInvariant(traits[0][0]) + traits[0][1..] + (traits.Length > 1 ? " - " + string.Join(" - ", traits.Skip(1)) : string.Empty);

            return string.Equals(Category, "professional", StringComparison.OrdinalIgnoreCase)
                ? "Professionell"
                : "Deutsche Stimme";
        }
    }

}

public sealed record VoicePage(IReadOnlyList<VoiceOption> Voices, string? NextPageToken, int? TotalCount);

public sealed record VoiceCatalogSnapshot(int Version, IReadOnlyList<VoiceOption> Voices, string? NextPageToken, int? TotalCount, bool IsComplete, DateTimeOffset SavedAtUtc);

public interface IVoiceCatalogStore
{
    Task<VoiceCatalogSnapshot?> ReadAsync(CancellationToken cancellationToken);
    Task SaveAsync(VoiceCatalogSnapshot snapshot, CancellationToken cancellationToken);
}

public interface IAudioDurationReader
{
    Task<TimeSpan> ReadAsync(string filePath, CancellationToken cancellationToken);
}

public sealed record VoiceFavorite(string VoiceId, string Comment);

public interface IVoiceFavoritesStore
{
    Task<IReadOnlyList<VoiceFavorite>> ReadAsync(CancellationToken cancellationToken);
    Task SaveAsync(IReadOnlyList<VoiceFavorite> favorites, CancellationToken cancellationToken);
}

public sealed record SpeechModel(string Id, string Name, bool SupportsAudioTags = false, int MaximumCharacters = 3000)
{
    public static IReadOnlyList<SpeechModel> Available { get; } =
    [
        new("eleven_v4", "Ausdrucksvoll", true, 10000),
        new("eleven_v4_turbo", "Schnell", true, 3000),
        new("eleven_v3", "Kreativ", true, 5000)
    ];
}

public sealed record SpeechVoiceSettings(double Stability, double SimilarityBoost);

public sealed record SpeechOutput(string FilePath);

public interface IElevenLabsApi
{
    Task<VoicePage> SearchVoicesAsync(string apiKey, string query, string? pageToken, CancellationToken cancellationToken);

    Task<SpeechOutput> GenerateAsync(
        string apiKey,
        string voiceId,
        string modelId,
        string text,
        SpeechVoiceSettings settings,
        string outputPath,
        IProgress<double>? progress,
        CancellationToken cancellationToken);
}

public interface IApiKeyStore
{
    Task SaveAsync(string apiKey, CancellationToken cancellationToken);

    Task<string?> ReadAsync(CancellationToken cancellationToken);

    Task DeleteAsync(CancellationToken cancellationToken);
}

public interface IAudioExporter
{
    Task ExportWavAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken);

    Task ExportMp3Async(string sourcePath, string destinationPath, CancellationToken cancellationToken);

    Task ExportFlacAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken);
}

public interface IPathProvider
{
    string Root { get; }

    string Projects { get; }

    string Logs { get; }

    string Output { get; }
}

public static class TextSectioner
{
    public static IReadOnlyList<TextSection> Split(string text, int maximumCharacters = 3000)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumCharacters, 50);
        var sections = new List<TextSection>();
        var remaining = text.Trim();
        while (remaining.Length > 0)
        {
            var count = Math.Min(maximumCharacters, remaining.Length);
            if (count < remaining.Length)
            {
                var boundary = remaining.LastIndexOfAny(['.', '!', '?', ';', ':', ' '], count - 1, count);
                if (boundary > maximumCharacters / 2) count = boundary + 1;
            }
            var part = remaining[..count].Trim();
            if (part.Length > 0) sections.Add(new(sections.Count, part));
            remaining = remaining[count..].TrimStart();
        }
        return sections;
    }
}
