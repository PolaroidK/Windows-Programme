using System.Text.Json;

namespace AblageLotse.Core;

/// <summary>Favoriten eines Archivs. Sie liegen im Benutzerprofil und verändern keine Ablagedateien.</summary>
public sealed class Favorites
{
    private readonly HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
    private readonly string file;
    private bool damaged;

    public Favorites(string file)
    {
        this.file = file;
        if (!File.Exists(file)) return;
        try
        {
            var saved = JsonSerializer.Deserialize<FavoriteFile>(File.ReadAllText(file));
            if (saved?.SchemaVersion != 1 || saved.Paths == null) throw new InvalidDataException();
            // Favoriten aus früheren Archivgliederungen ziehen mit an den heutigen Ort um.
            foreach (var path in saved.Paths) paths.Add(ArchiveBrowser.ValidateFolder(ArchiveAreas.MigrateTarget(path)));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            // Eine beschädigte Liste bleibt unverändert liegen und wird nicht überschrieben.
            paths.Clear(); damaged = true;
        }
    }

    public bool Contains(string path) => paths.Contains(path);

    /// <summary>Auch Dateien innerhalb eines Favoritenordners zählen dazu.</summary>
    public bool Covers(string path)
    {
        for (; path.Length > 0; path = ArchiveBrowser.Parent(path)) if (paths.Contains(path)) return true;
        return false;
    }

    public void Set(IEnumerable<string> entries, bool favorite) => Change(() =>
    {
        foreach (var entry in entries)
            if (favorite) paths.Add(ArchiveBrowser.ValidateFolder(entry)); else paths.Remove(entry);
    });

    /// <summary>Führt Favoriten nach Verschieben oder Umbenennen mit.</summary>
    public void Follow(IEnumerable<ArchiveMove> moves)
    {
        var mapped = paths.ToDictionary(path => path, path =>
        {
            var move = moves.FirstOrDefault(m => path.Equals(m.Source, StringComparison.OrdinalIgnoreCase) || path.StartsWith(m.Source + "/", StringComparison.OrdinalIgnoreCase));
            return move == null ? path : move.Destination + path[move.Source.Length..];
        });
        if (mapped.Any(pair => pair.Key != pair.Value)) Change(() => { paths.Clear(); paths.UnionWith(mapped.Values); });
    }

    private void Change(Action change)
    {
        if (damaged) throw new IOException("Die gespeicherten Favoriten sind beschädigt und werden nicht überschrieben.");
        var previous = paths.ToArray();
        try
        {
            change();
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            AtomicFiles.WriteText(file, JsonSerializer.Serialize(new FavoriteFile(1, paths.Order(StringComparer.OrdinalIgnoreCase).ToArray()), new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { paths.Clear(); paths.UnionWith(previous); throw; }
    }

    private sealed record FavoriteFile(int SchemaVersion, string[] Paths);
}
