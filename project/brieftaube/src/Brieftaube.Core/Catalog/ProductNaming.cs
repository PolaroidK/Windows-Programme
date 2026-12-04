using System.Text.RegularExpressions;

namespace Brieftaube.Core.Catalog;

public static partial class ProductNaming
{
    /// <summary>Produktname aus dem Release-Titel „&lt;Produktname&gt; &lt;Version&gt;“; null, wenn der Titel nicht so aufgebaut ist.</summary>
    public static string? FromTitle(string? title, string? version)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(version)) return null;
        var trimmed = title.Trim();
        foreach (var suffix in new[] { " " + version, " v" + version })
        {
            if (trimmed.Length > suffix.Length && trimmed.EndsWith(suffix, StringComparison.Ordinal))
            {
                var name = trimmed[..^suffix.Length].TrimEnd();
                return name.Length > 0 ? name : null;
            }
        }
        return null;
    }

    /// <summary>
    /// Ordnername ohne unter Windows ungültige Zeichen; null, wenn nichts Brauchbares bleibt. Umlaute, ß und
    /// Leerzeichen bleiben erhalten.
    /// </summary>
    public static string? ToFolderName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(character => invalid.Contains(character) || char.IsControl(character) ? ' ' : character).ToArray());
        cleaned = Spaces().Replace(cleaned, " ").Trim().TrimEnd('.', ' ');
        if (cleaned.Length == 0 || cleaned is "." or ".." || Reserved().IsMatch(cleaned)) return null;
        return cleaned;
    }

    /// <summary>Dateiname eines Release-Assets, wenn er als einzelner Dateiname sicher ist.</summary>
    public static bool IsSafeFileName(string name) =>
        ToFolderName(name) == name && !name.StartsWith('.');

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^(?:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(?:\..*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Reserved();
}
