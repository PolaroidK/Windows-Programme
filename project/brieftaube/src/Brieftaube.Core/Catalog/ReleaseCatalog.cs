using System.Text.RegularExpressions;
using Brieftaube.Core.GitHub;

namespace Brieftaube.Core.Catalog;

/// <summary>Tag nach dem gemeinsamen Standard: &lt;bereich&gt;/vX.Y (Monorepo) beziehungsweise vX.Y (Einzelrepo).</summary>
public sealed record TagInfo(string Area, string? Version, bool FollowsStandard)
{
    /// <summary>Zahlen der Version für den Vergleich; null ohne erkennbare Version.</summary>
    public int[]? VersionParts => Version?.Split('.').Select(int.Parse).ToArray();
}

public static partial class TagScheme
{
    public static TagInfo Parse(string tag)
    {
        var area = AreaTag().Match(tag);
        if (area.Success) return new TagInfo(area.Groups[1].Value, area.Groups[2].Value, true);
        var single = SingleTag().Match(tag);
        if (single.Success) return new TagInfo(string.Empty, single.Groups[1].Value, true);
        // Abweichende Tags: Bereich vor dem letzten Schrägstrich, Version aus einem erkennbaren Zahlenteil.
        var slash = tag.LastIndexOf('/');
        var prefix = slash > 0 ? tag[..slash] : string.Empty;
        var loose = LooseVersion().Match(tag[(slash + 1)..]);
        return new TagInfo(prefix, loose.Success ? loose.Groups[1].Value : null, false);
    }

    public static int Compare(int[]? left, int[]? right)
    {
        if (left is null || right is null) return (left is null ? 0 : 1) - (right is null ? 0 : 1);
        for (var index = 0; index < Math.Max(left.Length, right.Length); index++)
        {
            var difference = (index < left.Length ? left[index] : 0) - (index < right.Length ? right[index] : 0);
            if (difference != 0) return Math.Sign(difference);
        }
        return 0;
    }

    // Zwei- oder dreiteilige Versionen; MischWerk-UserApps verwenden etwa 0.1.473.
    [GeneratedRegex(@"^([a-z0-9]+(?:-[a-z0-9]+)*)/v([0-9]{1,6}\.[0-9]{1,6}(?:\.[0-9]{1,6})?)$")]
    private static partial Regex AreaTag();

    [GeneratedRegex(@"^v([0-9]{1,6}\.[0-9]{1,6}(?:\.[0-9]{1,6})?)$")]
    private static partial Regex SingleTag();

    [GeneratedRegex(@"^[vV]?([0-9]{1,6}(?:\.[0-9]{1,6}){0,3})$")]
    private static partial Regex LooseVersion();
}

/// <summary>
/// Neuestes veröffentlichtes Release eines Produkts (Repository und Bereich). <paramref name="OlderDigests"/> enthält die
/// SHA-256-Prüfsummen aller Dateien älterer veröffentlichter Releases desselben Bereichs: Nur eine Datei mit einer dieser
/// Prüfsummen gilt als veraltet und darf ersetzt werden.
/// </summary>
public sealed record ReleaseCandidate(string Repository, string RepositoryName, TagInfo Tag, GitHubRelease Release, IReadOnlyList<string> Hints,
    IReadOnlySet<string>? OlderDigests = null)
{
    /// <summary>Stabiler Schlüssel des Produkts: owner/repo#bereich.</summary>
    public string Key => $"{Repository}#{Tag.Area}";
    public bool IsMonorepoArea => Tag.Area.Length > 0;
    public string DisplayVersion => Tag.Version ?? Release.TagName;
}

public static class ReleaseCatalog
{
    /// <summary>
    /// Je Bereich das neueste veröffentlichte Release; Entwürfe und Vorabversionen zählen nicht. Bei
    /// standardgerechten Tags entscheidet die Version, sonst das Veröffentlichungsdatum (mit Hinweis).
    /// </summary>
    public static IReadOnlyList<ReleaseCandidate> SelectNewest(string repository, IEnumerable<GitHubRelease> releases)
    {
        var name = repository[(repository.IndexOf('/') + 1)..];
        return releases
            .Where(release => !release.Draft && !release.Prerelease && release.PublishedAt is not null)
            .Select(release => (Release: release, Tag: TagScheme.Parse(release.TagName)))
            .GroupBy(item => item.Tag.Area, StringComparer.Ordinal)
            .Select(group =>
            {
                var standard = group.All(item => item.Tag.FollowsStandard);
                var newest = standard
                    ? group.OrderByDescending(item => item.Tag.VersionParts, Comparer<int[]?>.Create(TagScheme.Compare))
                           .ThenByDescending(item => item.Release.PublishedAt).First()
                    : group.OrderByDescending(item => item.Release.PublishedAt).First();
                var hints = standard ? [] : new List<string>
                {
                    $"Tag „{newest.Release.TagName}“ folgt nicht dem Schema <bereich>/vX.Y beziehungsweise vX.Y; das neueste Release wurde nach dem Veröffentlichungsdatum gewählt.",
                };
                var older = group.Where(item => item.Release.Id != newest.Release.Id)
                    .SelectMany(item => item.Release.Assets)
                    .Select(asset => asset.Sha256)
                    .OfType<string>()
                    .ToHashSet(StringComparer.Ordinal);
                return new ReleaseCandidate(repository, name, newest.Tag, newest.Release, hints, older);
            })
            .OrderBy(candidate => candidate.Tag.Area, StringComparer.Ordinal)
            .ToList();
    }
}
