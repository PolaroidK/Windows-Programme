using System.Globalization;
using System.Text.RegularExpressions;

namespace SprecherAI.Application;

public sealed record VoicePurpose(string Name, params string[] Terms);

/// <summary>Lokaler Stimmenkatalog; Suche und Filter benötigen keine weiteren API-Anfragen.</summary>
public sealed class VoiceCatalog
{
    public const string AllPurposes = "Alle Einsatzbereiche";
    public const string UnassignedPurpose = "Ohne Zuordnung";
    private static readonly StringComparer GermanNames = StringComparer.Create(CultureInfo.GetCultureInfo("de-DE"), true);
    private static readonly CompareInfo GermanComparison = CultureInfo.GetCultureInfo("de-DE").CompareInfo;
    private readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);

    public static IReadOnlyList<VoicePurpose> Purposes { get; } =
    [
        new("Geschichten", "narrative story", "storytelling", "audio drama", "stories", "geschichte", "geschichten", "hörspiel"),
        new("Podcasts", "podcast", "podcasts"),
        new("Nachrichten", "news", "newscast", "newsreader", "nachrichten"),
        new("Hörbücher", "audiobook", "audiobooks", "hörbuch", "hörbücher"),
        new("Werbung", "advertisement", "advertising", "commercial", "commercials", "werbung"),
        new("E-Learning", "e learning", "educational", "education", "informative educational", "lernvideo"),
        new("Charaktere und Gaming", "characters animation", "character", "characters", "gaming", "animation"),
        new("Gespräche", "conversational", "conversation", "gespräch", "gespräche"),
        new("Unterhaltung", "entertainment tv", "entertainment", "unterhaltung"),
        new("Social Media", "social media")
    ];

    private static readonly (string Name, Regex Matcher)[] PurposeMatchers = Purposes.Select(purpose =>
        (purpose.Name, new Regex(@"(?<!\p{L})(?:" + string.Join('|', purpose.Terms.Select(Regex.Escape)) + @")(?!\p{L})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))).ToArray();

    public int Count => entries.Count;

    public IReadOnlyList<VoiceOption> AllVoices => entries.Values.Select(entry => entry.Voice).ToArray();

    public void Clear() => entries.Clear();

    public static IReadOnlyList<string> FindPurposeNames(VoiceOption voice)
    {
        var source = Regex.Replace($"{voice.UseCase} {voice.Name} {voice.Description}", @"[_\-\s]+", " ");
        return PurposeMatchers.Where(purpose => purpose.Matcher.IsMatch(source)).Select(purpose => purpose.Name).ToArray();
    }

    public void AddPage(IEnumerable<VoiceOption> voices)
    {
        foreach (var voice in voices)
        {
            if (entries.ContainsKey(voice.VoiceId)) continue;
            var purposes = FindPurposeNames(voice).ToHashSet(StringComparer.Ordinal);
            entries.Add(voice.VoiceId, new Entry(voice, purposes));
        }
    }

    public IReadOnlyList<VoiceOption> Filter(string? name, string purpose)
    {
        var query = name?.Trim() ?? string.Empty;
        return entries.Values
            .Where(entry => (query.Length == 0 || GermanComparison.IndexOf(entry.Voice.Name, query, CompareOptions.IgnoreCase) >= 0) &&
                (purpose == AllPurposes || (purpose == UnassignedPurpose ? entry.Purposes.Count == 0 : entry.Purposes.Contains(purpose))))
            .Select(entry => entry.Voice)
            .OrderBy(voice => voice.Name, GermanNames)
            .ThenBy(voice => voice.VoiceId, StringComparer.Ordinal)
            .ToArray();
    }

    private sealed record Entry(VoiceOption Voice, HashSet<string> Purposes);
}
