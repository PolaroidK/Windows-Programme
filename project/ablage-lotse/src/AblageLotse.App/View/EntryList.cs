using AblageLotse.Core;

namespace AblageLotse.App;

internal sealed record EntryQuery(string Folder, string Text, bool Here, ArchiveFilter Filter, ArchiveSort Sort, bool Descending)
{
    public bool IsSearch => Text.Length > 0;
    /// <summary>Treffer aus einem ganzen Teilbaum benötigen die Ortsspalte.</summary>
    public bool IsFlat => IsSearch || Filter != ArchiveFilter.All;
    private string Scope => Here || !IsSearch ? Folder : "";

    public EntryList Run(ArchiveSession? session)
    {
        var now = DateTime.UtcNow;
        IReadOnlyList<ArchiveEntry> entries = session == null ? []
            : IsSearch ? session.Search.Search(session.Files, Text, Scope)
                .Where(hit => Filter == ArchiveFilter.Favorites ? session.Favorites.Covers(hit.File.RelativePath) : ArchiveBrowser.Matches(hit.File, Filter, now))
                .Select(hit => new ArchiveEntry(hit.File.Name, hit.File.RelativePath, false, hit.File, SearchHint: hit.Hint)).ToArray()
            : Filter == ArchiveFilter.Favorites ? ArchiveBrowser.FavoriteEntries(session.Files, session.Folders, session.Favorites)
            : Filter != ArchiveFilter.All ? ArchiveBrowser.Filter(session.Files, Scope, Filter, now)
            : ArchiveBrowser.List(session.Files, Folder, directories: session.Folders);
        if (session != null) entries = entries.Select(e => session.Favorites.Contains(e.RelativePath) ? e with { IsFavorite = true } : e).ToArray();
        entries = ArchiveBrowser.Sort(entries, Sort, Descending);
        return new(entries, Title, CountLabel(entries));
    }

    private string Title => IsSearch ? "Suchergebnisse" : Filter == ArchiveFilter.Favorites ? "Favoriten" : Filter != ArchiveFilter.All ? "Gefilterte Dateien"
        : ArchiveBrowser.Label(Folder.Length == 0 ? "Meine Themen" : Folder);

    private string CountLabel(IReadOnlyList<ArchiveEntry> entries)
    {
        bool favorites = Filter == ArchiveFilter.Favorites && !IsSearch;
        if (entries.Count == 0) return favorites ? "Noch keine Favoriten" : IsFlat ? "Keine Treffer" : "Ordner ist leer";
        if (IsFlat && !favorites) return entries.Count == 1 ? "1 Treffer" : $"{entries.Count} Treffer";
        int folders = entries.Count(e => e.IsDirectory), files = entries.Count - folders;
        return string.Join(" · ", new[] { folders > 0 ? $"{folders} Ordner" : "", files == 1 ? "1 Datei" : files > 0 ? $"{files} Dateien" : "" }.Where(s => s.Length > 0));
    }
}

/// <summary>Inhalt der Dateiliste für genau eine Ansicht.</summary>
internal sealed record EntryList(IReadOnlyList<ArchiveEntry> Entries, string Title, string CountLabel);
