using System.Text.RegularExpressions;

namespace AblageLotse.Core;

public static class ArchiveAreas
{
    public static readonly string[] All = ["Eingang", "Knuddels", "Radio", "GitHub", "Android", "Persönliches", "Archiv"];
    private static readonly HashSet<string> Reserved = new(["AblageLotse", "project", "build", "dist", "node_modules", "bin", "obj", "tmp", "output"], StringComparer.OrdinalIgnoreCase);
    public static bool IsArea(string name) => !string.IsNullOrWhiteSpace(name) && !name.StartsWith('.') &&
        !name.Contains('/') && !name.Contains('\\') && name == SafeName(name) && !Reserved.Contains(name);
    public static string[] ForRoot(string root) => new[] { "Eingang", "Archiv" }.Concat(Directory.EnumerateDirectories(root)
        .Where(p => (File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0).Select(Path.GetFileName).OfType<string>().Where(IsArea))
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    public static string Label(string area) => area;
    public static bool IsArchivePath(string path)
    {
        if (Path.IsPathRooted(path)) return false;
        var parts = path.Replace('\\', '/').Split('/');
        return parts.Length > 1 && IsArea(parts[0]) && parts.All(p => p.Length > 0 && p is not "." and not ".." &&
            !p.Equals(".git", StringComparison.OrdinalIgnoreCase) && p == SafeName(p));
    }

    public static string MigrateTarget(string path)
    {
        (string Old, string New)[] mappings = [("10-Daten/Zugangsdaten/Knuddels", "Knuddels/FTP-Zugänge"),
            ("10-Daten/Signierschlüssel/Android", "Android/Signierschlüssel"), ("20-Wissen/Knuddels", "Knuddels"),
            ("20-Wissen/Radio", "Radio"), ("30-Vorlagen/Knuddels", "Knuddels"), ("30-Vorlagen/GitHub", "GitHub"),
            ("00-Eingang", "Eingang"), ("10-Daten", "Persönliches"), ("20-Wissen", "Eingang"), ("30-Vorlagen", "Eingang"), ("90-Archiv", "Archiv")];
        foreach (var (old, target) in mappings)
            if (path.Equals(old, StringComparison.OrdinalIgnoreCase) || path.StartsWith(old + "/", StringComparison.OrdinalIgnoreCase)) return target + path[old.Length..];
        return path;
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
    public static bool IsSensitive(string path) => Regex.IsMatch(path, @"(?i)(passwor[dt]|kennwort|zugangsdaten|ftp[\W_]|wiederherstellung|recovery.?codes|private.?key|signierschl|\.env$|\.(pfx|p12|pem|key|jks|keystore)$)");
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
