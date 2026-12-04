using System.Text.RegularExpressions;

namespace AblageLotse.Core;

public static class ArchiveAreas
{
    /// <summary>Hauptordner für Zugangsdaten; sein Inhalt ist immer geschützt.</summary>
    public const string Access = "Zugänge";
    public static readonly string[] All = ["Eingang", "Knuddels", "Radio", "GitHub", "Android", Access, "Archiv"];
    private static readonly HashSet<string> Reserved = new(["AblageLotse", "project", "build", "dist", "node_modules", "bin", "obj", "tmp", "output"], StringComparer.OrdinalIgnoreCase);
    public static bool IsArea(string name) => !string.IsNullOrWhiteSpace(name) && !name.StartsWith('.') &&
        !name.Contains('/') && !name.Contains('\\') && name == SafeName(name) && !Reserved.Contains(name);
    public static string[] ForRoot(string root) => new[] { "Eingang", "Archiv" }.Concat(Directory.EnumerateDirectories(root)
        .Where(p => (File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0).Select(Path.GetFileName).OfType<string>().Where(IsArea))
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    public static string Label(string area) => area;
    /// <summary>Reihenfolge der Themen unter dem Eingang in der Seitenleiste: Zugänge fest oben, Archiv unten, dazwischen alphabetisch.</summary>
    public static IReadOnlyList<string> SidebarOrder(IEnumerable<string> areas) => areas.Where(a => !a.Equals("Eingang", StringComparison.OrdinalIgnoreCase))
        .OrderBy(a => a.Equals(Access, StringComparison.OrdinalIgnoreCase) ? 0 : a.Equals("Archiv", StringComparison.OrdinalIgnoreCase) ? 2 : 1)
        .ThenBy(a => a, StringComparer.CurrentCultureIgnoreCase).ToArray();
    public static bool IsArchivePath(string path)
    {
        if (Path.IsPathRooted(path)) return false;
        var parts = path.Replace('\\', '/').Split('/');
        return parts.Length > 1 && IsArea(parts[0]) && parts.All(p => p.Length > 0 && p is not "." and not ".." &&
            !p.Equals(".git", StringComparison.OrdinalIgnoreCase) && p == SafeName(p));
    }

    /// <summary>
    /// Umzüge früherer Archivgliederungen; ältere Ziele zuerst, damit Ketten wie 20-Wissen/Knuddels/Hall-of-Games bis zum heutigen Ziel führen.
    /// Gilt für gespeicherte Regelziele, Favoriten und den zuletzt geöffneten Ordner.
    /// </summary>
    internal static readonly (string Old, string New)[] Moves =
    [
        ("00-Eingang", "Eingang"), ("10-Daten/Zugangsdaten/Knuddels", "Knuddels/FTP-Zugänge"), ("10-Daten/Signierschlüssel/Android", Access + "/Android-Signierung"),
        ("10-Daten", Access), ("20-Wissen/Knuddels", "Knuddels"), ("20-Wissen/Radio", "Radio"), ("20-Wissen", "Eingang"),
        ("30-Vorlagen/Knuddels", "Knuddels"), ("30-Vorlagen/GitHub", "GitHub"), ("30-Vorlagen", "Eingang"), ("90-Archiv", "Archiv"),
        ("Persönliches/Wiederherstellungscodes.md", Access + "/Wiederherstellungscodes.md"), ("Persönliches", Access),
        ("Android/Signierschlüssel", Access + "/Android-Signierung"), ("GitHub/Orvonkey Token Alex.txt", Access + "/GitHub-Token Orvonkey.txt"),
        ("Knuddels/Apple Dev ID.json", Access + "/Apple Dev ID.json"), ("Knuddels/FTP-Zugänge/ftp.md", Access + "/Knuddels-FTP.md"), ("Knuddels/FTP-Zugänge", Access),
        ("Android/Allgemeine Prompts", "Android/Prompts"), ("Knuddels/Allgemeine-Prompts", "Knuddels/Prompts"),
        ("Knuddels/Hall-of-Games/Hall of Games Logo", "Knuddels/Hall of Games/Bilder"), ("Knuddels/Hall-of-Games/Hintergrund Channel", "Knuddels/Hall of Games/Bilder"),
        ("Knuddels/Hall-of-Games/Profilbild Bot", "Knuddels/Hall of Games/Bilder"), ("Knuddels/Hall-of-Games/Knuddel Memory Bilder", "Knuddels/Hall of Games/Bilder/Memory-Karten"),
        ("Knuddels/Hall-of-Games/Knuddel Vorlagen", "Knuddels/Hall of Games/Bilder/Knuddel-Figuren"), ("Knuddels/Hall-of-Games/Spiele Prompts (offen)", "Knuddels/Hall of Games/Spielideen"),
        ("Knuddels/Hall-of-Games", "Knuddels/Hall of Games"), ("Knuddels/MischWerk/MischWerk", "Knuddels/MischWerk/Bilder/Deko"),
        ("Knuddels/MischWerk/Platzhalter Homepage", "Knuddels/MischWerk/Bilder/Homepage-Platzhalter"), ("Knuddels/OnlyMen/Assets", "Knuddels/OnlyMen/Bilder"),
        ("Knuddels/OnlyMen/Background", "Knuddels/OnlyMen/Bilder"), ("Knuddels/OnlyMen/Bot-Nick Bild", "Knuddels/OnlyMen/Bilder"), ("Radio/AutoDJ", "Radio"),
    ];

    /// <summary>Verwaltungsdatei im Archivstamm, etwa .gitattributes, .editorconfig, agent-rules.json oder README.md. Untermodule bleiben ausgenommen.</summary>
    public static bool IsAdministrativeFile(string path) =>
        path.Length > 0 && !path.Contains('/') && !path.Contains('\\') && !path.Equals(".gitmodules", StringComparison.OrdinalIgnoreCase) && path == SafeName(path);

    /// <summary>Einheitliche Unterordner eines Projektordners, auf Wunsch beim Anlegen mit erstellt.</summary>
    public static readonly string[] ProjectSubfolders = ["Bilder", "Prompts"];

    /// <summary>
    /// Unterordner „Bilder“ des Importziels, falls vorhanden. Er wird nur vorgeschlagen; ohne Bestätigung bleibt das gewählte Ziel.
    /// Eingang und Zugänge erhalten keinen Vorschlag.
    /// </summary>
    public static string? ImageFolderFor(string folder, Func<string, bool> exists)
    {
        folder = folder.Replace('\\', '/').Trim('/');
        var area = folder.Split('/')[0];
        if (folder.Length == 0 || area.Equals("Eingang", StringComparison.OrdinalIgnoreCase) || area.Equals(Access, StringComparison.OrdinalIgnoreCase)) return null;
        if (folder.Split('/')[^1].Equals(ProjectSubfolders[0], StringComparison.OrdinalIgnoreCase)) return null;
        var images = folder + "/" + ProjectSubfolders[0];
        return exists(images) ? images : null;
    }

    /// <summary>Statuswort im Ordnernamen, etwa „offen“ oder „final“; solche Namen veralten, sobald sich der Stand ändert.</summary>
    public static string? StatusWord(string name) =>
        Regex.Match(name, @"(?<![\p{L}\p{N}])(offen|neu|final|alt)(?![\p{L}\p{N}])", RegexOptions.IgnoreCase) is { Success: true } match ? match.Value.ToLowerInvariant() : null;

    public static string MigrateTarget(string path)
    {
        path = path.Replace('\\', '/').Trim('/').Normalize(System.Text.NormalizationForm.FormC);
        // Der Reihe nach: Spezifische Einträge stehen vor allgemeinen, ältere Gliederungen vor neueren,
        // sodass etwa 20-Wissen/Knuddels/Hall-of-Games bis zum heutigen Ziel weiterläuft.
        foreach (var (old, target) in Moves)
            if (path.Equals(old, StringComparison.OrdinalIgnoreCase) || path.StartsWith(old + "/", StringComparison.OrdinalIgnoreCase))
                path = target + path[old.Length..];
        // Bilder, die direkt in Knuddels/MischWerk lagen, liegen jetzt in dessen Unterordner Bilder.
        const string mischWerk = "Knuddels/MischWerk/";
        if (path.StartsWith(mischWerk, StringComparison.OrdinalIgnoreCase) && !path[mischWerk.Length..].Contains('/') && FileFormats.Images.Contains(Path.GetExtension(path)))
            path = mischWerk + "Bilder/" + path[mischWerk.Length..];
        return path;
    }

    /// <summary>Startordner für „Als Kopie verwenden …“: der geöffnete Themenordner, sonst der Eingang. Kopien landen nie von selbst in „Zugänge“.</summary>
    public static string CopyStartFolder(string currentFolder)
    {
        var area = currentFolder.Replace('\\', '/').Split('/')[0];
        return currentFolder.Length == 0 || area.Equals(Access, StringComparison.OrdinalIgnoreCase) ? "Eingang" : currentFolder;
    }

    /// <summary>Ein gespeichertes Ziel, das es nicht mehr gibt, fällt still auf den nächsten vorhandenen Elternordner zurück; notfalls auf die Archivwurzel ("").</summary>
    public static string NearestExisting(string path, Func<string, bool> exists)
    {
        for (path = MigrateTarget(path); path.Length > 0; path = path.Contains('/') ? path[..path.LastIndexOf('/')] : "")
            if (exists(path)) return path;
        return "";
    }

    public static string SafeName(string name)
    {
        // Gültige Originalzeichen bleiben erhalten, auch Umlaute, ß und Leerzeichen.
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(name.Where(c => !invalid.Contains(c)).ToArray()).TrimEnd('.', ' ');
        if (string.IsNullOrWhiteSpace(safe)) safe = "Datei";
        if (Regex.IsMatch(Path.GetFileNameWithoutExtension(safe).TrimEnd(' ', '.'), @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", RegexOptions.IgnoreCase)) safe = "_" + safe;
        return safe;
    }
}

public sealed record ArchiveFile(string FullPath, string RelativePath, string Area, long Size, DateTime ModifiedUtc)
{
    public string Name => Path.GetFileName(FullPath);
    public string AreaLabel => ArchiveAreas.Label(Area);
    public string Type => FileFormats.Kind(FullPath);
    public string SizeLabel => Size < 1024 ? $"{Size} B" : Size < 1048576 ? $"{Size / 1024d:N1} KB" : $"{Size / 1048576d:N1} MB";
    public string ModifiedLabel => ModifiedUtc.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
}

public sealed record SortRule
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; init; } = "Eigene Regel";
    public string Match { get; init; } = "";
    public string Area { get; init; } = "Eingang";
    public string Folder { get; init; } = "";
    public bool Enabled { get; init; } = true;
    public RuleDeletionPause? DeletionPause { get; init; }
}

public sealed record RuleDeletionPause(Guid Batch, string Area, string Folder, string Name, string Match, string? RecycledPath = null);

public sealed record SortDecision(string Area, string Folder, string Reason, bool NeedsReview = false)
{
    public string RelativeFolder => string.IsNullOrEmpty(Folder) ? Area : Area + "/" + Folder;
}

public sealed record ImportResult(string Source, string Destination, string Message, bool Success, bool Duplicate = false);

public static class FileFormats
{
    public static readonly HashSet<string> Text = new(".txt .md .markdown .json .jsonl .xml .yaml .yml .toml .ini .cfg .conf .config .log .csv .tsv .sql .cs .fs .vb .js .mjs .cjs .ts .tsx .jsx .py .ps1 .psm1 .sh .bat .cmd .c .h .cpp .hpp .java .kt .kts .swift .go .rs .php .rb .r .css .scss .less .html .htm .xhtml .svg .tex .bib .rst .adoc .properties .gitignore .editorconfig .env .eml .ics .vcf .srt .vtt .ass .nfo .url .dockerfile".Split(' '), StringComparer.OrdinalIgnoreCase);
    public static readonly HashSet<string> Images = new(".jpg .jpeg .png .bmp .gif .tif .tiff .ico .webp .avif .heic .heif .raw .dng .psd .xcf".Split(' '), StringComparer.OrdinalIgnoreCase);
    public static readonly HashSet<string> Media = new(".mp3 .wav .flac .ogg .opus .aac .m4a .wma .aiff .mp4 .mkv .mov .avi .webm .wmv .m4v .mpeg .mpg".Split(' '), StringComparer.OrdinalIgnoreCase);
    public static readonly HashSet<string> Packages = new(".docx .docm .dotx .dotm .xlsx .xlsm .xltx .pptx .pptm .potx .odt .ods .odp .ott .ots .otp .epub".Split(' '), StringComparer.OrdinalIgnoreCase);
    public static readonly HashSet<string> Archives = new(".zip .7z .rar .tar .gz .bz2 .xz .tgz .tbz2 .zst .lz .lzh .cab .iso".Split(' '), StringComparer.OrdinalIgnoreCase);
    /// <summary>
    /// Geschützt ist alles im Hauptordner „Zugänge“ – erkannt an einem Pfadsegment, auch in absoluten Pfaden – sowie jede Datei,
    /// deren Pfad auf Zugangsdaten hindeutet. Geschützte Dateien erhalten keine Vorschau, keine Inhaltssuche und keinen internen Editor.
    /// </summary>
    public static bool IsSensitive(string path)
    {
        var normalized = path.Normalize(System.Text.NormalizationForm.FormC);
        if (normalized.Split('/', '\\').Any(part => part.Equals(ArchiveAreas.Access, StringComparison.OrdinalIgnoreCase))) return true;
        return Regex.IsMatch(normalized, @"(?i)(passwor[dt]|kennwort|zugangsdaten|ftp[\W_]|wiederherstellung|recovery.?codes|private.?key|signierschl|token|secret|api[-_ ]?key|\.env$|\.(pfx|p12|pem|key|jks|keystore)$)");
    }
    public static bool IsExecutable(string path) => new[] { ".exe", ".msi", ".com", ".scr", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".lnk", ".url", ".hta", ".reg" }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    public static string Kind(string path)
    {
        var ext = Path.GetExtension(path);
        if (ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase)) return "PDF";
        if (Packages.Contains(ext)) return "Office / E-Book";
        if (Images.Contains(ext)) return "Bild";
        if (Media.Contains(ext)) return "Audio / Video";
        if (Archives.Contains(ext)) return "Archivdatei";
        if (Text.Contains(ext)) return "Text / Quellcode";
        return string.IsNullOrEmpty(ext) ? "Datei ohne Endung" : ext.TrimStart('.').ToUpperInvariant() + "-Datei";
    }
}
