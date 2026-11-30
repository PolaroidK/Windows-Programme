namespace AblageLotse.Core;

public sealed record ArchiveEntry(string Name, string RelativePath, bool IsDirectory, ArchiveFile? File, int FileCount = 0, string SearchHint = "", bool IsFavorite = false)
{
    public string Type => IsDirectory ? "Ordner" : File?.Type ?? "Datei";
    public string ContentLabel => IsDirectory ? FileCount == 1 ? "1 Datei" : $"{FileCount} Dateien" : File?.SizeLabel ?? "";
    public string ModifiedLabel => File?.ModifiedLabel ?? "";
    public long SortSize => IsDirectory ? FileCount : File?.Size ?? 0;
    public DateTime SortModified => File?.ModifiedUtc ?? DateTime.MinValue;
    public string Location => ArchiveBrowser.FriendlyPath(ArchiveBrowser.Parent(RelativePath));
}

public enum ArchiveFilter { All, Documents, Images, Media, Recent, Favorites }
public enum ArchiveSort { None, Name, Location, Type, Size, Modified }

/// <summary>Zeigt direkte Ordnerinhalte. Erst eine bewusste Suche durchsucht den jeweiligen Teilbaum.</summary>
public static class ArchiveBrowser
{
    public static IReadOnlyList<ArchiveEntry> List(IReadOnlyList<ArchiveFile> files, string folder = "", string query = "", IEnumerable<string>? directories = null)
    {
        folder = ValidateFolder(folder);
        var folders = new HashSet<string>(["Eingang", "Archiv"], StringComparer.OrdinalIgnoreCase);
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var directory in directories ?? []) folders.Add(ValidateFolder(directory));
        foreach (var file in files)
        {
            var parent = Parent(file.RelativePath);
            while (parent.Length > 0) { folders.Add(parent); counts[parent] = counts.GetValueOrDefault(parent) + 1; parent = Parent(parent); }
        }
        query = query.Trim();
        var scoped = files.Where(f => IsBelow(f.RelativePath, folder)).ToArray();
        if (query.Length == 0 && folder.Length == 0)
            return folders.Where(ArchiveAreas.IsArea).OrderBy(a => a == "Eingang" ? 0 : a == "Archiv" ? 2 : 1)
                .ThenBy(a => a, StringComparer.CurrentCultureIgnoreCase)
                .Select(a => new ArchiveEntry(ArchiveAreas.Label(a), a, true, null, counts.GetValueOrDefault(a))).ToArray();
        var result = folders.Where(f => f.Length > 0 && IsBelow(f, folder) &&
                (query.Length == 0 ? Parent(f).Equals(folder, StringComparison.OrdinalIgnoreCase) : Label(f).Contains(query, StringComparison.CurrentCultureIgnoreCase)))
            .Select(f => new ArchiveEntry(Label(f), f, true, null, counts.GetValueOrDefault(f)))
            .OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .Concat(scoped.Where(f => query.Length == 0 ? Parent(f.RelativePath).Equals(folder, StringComparison.OrdinalIgnoreCase) :
                    (f.Name + " " + f.Type).Contains(query, StringComparison.CurrentCultureIgnoreCase))
                .Select(f => new ArchiveEntry(f.Name, f.RelativePath, false, f))
                .OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)).ToArray();
        return result;
    }

    public static bool Matches(ArchiveFile file, ArchiveFilter filter, DateTime nowUtc) => filter switch
    {
        ArchiveFilter.Images => FileFormats.Images.Contains(Path.GetExtension(file.Name)),
        ArchiveFilter.Media => FileFormats.Media.Contains(Path.GetExtension(file.Name)),
        ArchiveFilter.Recent => file.ModifiedUtc >= nowUtc.AddDays(-7),
        ArchiveFilter.Documents => FileFormats.Text.Contains(Path.GetExtension(file.Name)) || FileFormats.Packages.Contains(Path.GetExtension(file.Name)) || Path.GetExtension(file.Name).ToLowerInvariant() is ".pdf" or ".rtf" or ".doc" or ".xls" or ".ppt",
        _ => true
    };

    /// <summary>Passende Dateien des gesamten Teilbaums, zuletzt geänderte zuerst.</summary>
    public static IReadOnlyList<ArchiveEntry> Filter(IReadOnlyList<ArchiveFile> files, string folder, ArchiveFilter filter, DateTime nowUtc) =>
        files.Where(f => IsBelow(f.RelativePath, ValidateFolder(folder)) && Matches(f, filter, nowUtc)).OrderByDescending(f => f.ModifiedUtc)
            .Select(f => new ArchiveEntry(f.Name, f.RelativePath, false, f)).ToArray();

    /// <summary>Vorhandene Favoriten, Ordner zuerst. Fehlende Einträge bleiben ausgeblendet.</summary>
    public static IReadOnlyList<ArchiveEntry> FavoriteEntries(IReadOnlyList<ArchiveFile> files, IEnumerable<string> directories, Favorites favorites) =>
        directories.Where(favorites.Contains).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(d => new ArchiveEntry(Label(d), d, true, null, files.Count(f => IsBelow(f.RelativePath, d)))).OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .Concat(files.Where(f => favorites.Contains(f.RelativePath)).OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).Select(f => new ArchiveEntry(f.Name, f.RelativePath, false, f))).ToArray();

    /// <summary>Ordner bleiben vor Dateien; Größe und Datum werden als Werte statt als Anzeigetext verglichen.</summary>
    public static IReadOnlyList<ArchiveEntry> Sort(IReadOnlyList<ArchiveEntry> entries, ArchiveSort sort, bool descending)
    {
        if (sort == ArchiveSort.None) return entries;
        var text = StringComparer.CurrentCultureIgnoreCase;
        IOrderedEnumerable<ArchiveEntry> By<T>(Func<ArchiveEntry, T> key, IComparer<T>? comparer = null)
        {
            var folders = entries.OrderBy(e => e.IsDirectory ? 0 : 1);
            return descending ? folders.ThenByDescending(key, comparer) : folders.ThenBy(key, comparer);
        }
        var sorted = sort switch
        {
            ArchiveSort.Location => By(e => e.Location, text),
            ArchiveSort.Type => By(e => e.Type, text),
            ArchiveSort.Size => By(e => e.SortSize),
            ArchiveSort.Modified => By(e => e.SortModified),
            _ => By(e => e.Name, text)
        };
        return sorted.ThenBy(e => e.Name, text).ToArray();
    }

    public static string ValidateFolder(string path)
    {
        if (path.Length == 0) return "";
        if (Path.IsPathRooted(path)) throw new InvalidDataException("Ordner liegt außerhalb des Archivs.");
        path = path.Replace('\\', '/').TrimEnd('/');
        if ((!ArchiveAreas.IsArea(path) && !ArchiveAreas.IsArchivePath(path)) || path.Split('/').Any(p => p is "" or "." or ".."))
            throw new InvalidDataException("Ordner liegt außerhalb des Archivs.");
        return path;
    }
    public static string Parent(string path)
    {
        path = path.Replace('\\', '/').TrimEnd('/');
        var index = path.LastIndexOf('/');
        return index < 0 ? "" : path[..index];
    }
    public static string Label(string path) => ArchiveAreas.All.Contains(path) ? ArchiveAreas.Label(path) : path[(path.LastIndexOf('/') + 1)..];
    public static string FriendlyPath(string path) => path.Length == 0 ? "Übersicht" : string.Join(" › ", path.Split('/').Select((p, i) => i == 0 ? ArchiveAreas.Label(p) : p));
    private static bool IsBelow(string path, string folder) => folder.Length == 0 || path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase);
}
