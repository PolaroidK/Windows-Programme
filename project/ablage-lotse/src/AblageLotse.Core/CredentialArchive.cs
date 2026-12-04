using System.Formats.Tar;

namespace AblageLotse.Core;

/// <summary>Inhalt des geschützten Bereichs Zugänge/: Dateien relativ zu Zugänge/ mit „/“ als Trenner.</summary>
public sealed class CredentialFiles
{
    public static CredentialFiles Empty { get; } = new(new Dictionary<string, byte[]>());
    public IReadOnlyDictionary<string, byte[]> Files { get; }
    public CredentialFiles(IReadOnlyDictionary<string, byte[]> files) => Files = files;
    public bool IsEmpty => Files.Count == 0;

    public bool SameAs(CredentialFiles other) => Differences(other).Count == 0;

    /// <summary>Relative Pfade, die nur auf einer Seite vorkommen oder sich im Inhalt unterscheiden.</summary>
    public IReadOnlyList<string> Differences(CredentialFiles other) =>
        Files.Keys.Union(other.Files.Keys, StringComparer.OrdinalIgnoreCase)
            .Where(p => !Files.TryGetValue(p, out var a) || !other.Files.TryGetValue(p, out var b) || !a.AsSpan().SequenceEqual(b))
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
}

/// <summary>
/// Liest, packt und schreibt die Zugänge. Das Tar-Format entspricht dem dokumentierten Aufruf
/// <c>tar -c Zugänge</c> im Archivstamm: Einträge beginnen mit „Zugänge/“.
/// </summary>
public static class CredentialArchive
{
    public const string Folder = ArchiveAreas.Access;
    public const string ArchiveName = "Zugangsdaten.tar.gpg";
    public const string ArchivePath = Folder + "/" + ArchiveName;
    private const long MaxTotal = 256L * 1024 * 1024;

    public static string FolderPath(string root) => Path.Combine(root, Folder);
    public static string ArchiveFullPath(string root) => Path.Combine(root, Folder, ArchiveName);

    /// <summary>Ist der Pfad (relativ zum Archivstamm, „/“ als Trenner) eine Klartextdatei der Zugänge?</summary>
    public static bool IsPlainPath(string path)
    {
        path = path.Replace('\\', '/');
        return path.StartsWith(Folder + "/", StringComparison.OrdinalIgnoreCase) && !path.Equals(ArchivePath, StringComparison.OrdinalIgnoreCase);
    }

    public static CredentialFiles ReadLocal(string root)
    {
        var folder = FolderPath(root);
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(folder)) return new(files);
        ArchiveRepository.AssertNoLinks(folder);
        long total = 0;
        foreach (var entry in Directory.EnumerateFileSystemEntries(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false }))
        {
            ArchiveRepository.AssertNoLinks(entry);
            if (Directory.Exists(entry)) continue;
            var relative = Path.GetRelativePath(folder, entry).Replace('\\', '/');
            if (relative.Equals(ArchiveName, StringComparison.OrdinalIgnoreCase) || IsPartial(relative)) continue;
            var bytes = File.ReadAllBytes(entry);
            if ((total += bytes.Length) > MaxTotal) throw new InvalidDataException("Die Zugänge sind zu groß für das verschlüsselte Archiv.");
            files[relative] = bytes;
        }
        return new(files);
    }

    public static byte[] Pack(CredentialFiles content)
    {
        using var stream = new MemoryStream();
        using (var writer = new TarWriter(stream, TarEntryFormat.Pax, leaveOpen: true))
        {
            var directories = content.Files.Keys.SelectMany(Parents).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal);
            writer.WriteEntry(new PaxTarEntry(TarEntryType.Directory, Folder + "/"));
            foreach (var directory in directories) writer.WriteEntry(new PaxTarEntry(TarEntryType.Directory, Folder + "/" + directory + "/"));
            foreach (var (path, bytes) in content.Files.OrderBy(p => p.Key, StringComparer.Ordinal))
                writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, Folder + "/" + path) { DataStream = new MemoryStream(bytes, false) });
        }
        return stream.ToArray();
    }

    /// <summary>Liest ein Tar-Archiv; nur reguläre Dateien und Ordner unter Zugänge/ mit gültigen Namen sind zulässig.</summary>
    public static CredentialFiles Unpack(byte[] tar)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        using var reader = new TarReader(new MemoryStream(tar, false));
        long total = 0;
        while (reader.GetNextEntry(copyData: false) is { } entry)
        {
            var name = entry.Name.Replace('\\', '/');
            if (name.StartsWith("./", StringComparison.Ordinal)) name = name[2..];
            // Globale pax-Kopfeinträge (etwa von Python oder git archive) tragen nur Metadaten und keine Datei.
            if (entry.EntryType is TarEntryType.GlobalExtendedAttributes) continue;
            if (entry.EntryType is TarEntryType.Directory) { if (name.TrimEnd('/') == Folder || Valid(name.TrimEnd('/'))) continue; }
            else if (entry.EntryType is TarEntryType.RegularFile or TarEntryType.V7RegularFile && Valid(name))
            {
                var relative = name[(Folder.Length + 1)..];
                // Ältere Archive enthalten ihre eigene Vorgängerdatei; sie wird nie entpackt.
                if (relative.Equals(ArchiveName, StringComparison.OrdinalIgnoreCase)) continue;
                if ((total += entry.Length) > MaxTotal) throw new InvalidDataException("Das Archiv der Zugänge ist unerwartet groß. Es wurde nichts verändert.");
                using var data = new MemoryStream();
                entry.DataStream?.CopyTo(data);
                files[relative] = data.ToArray();
                continue;
            }
            throw new InvalidDataException("Das Archiv der Zugänge enthält einen unzulässigen Eintrag. Es wurde nichts verändert.");
        }
        return new(files);
    }

    /// <summary>
    /// Bringt Zugänge/ auf den Stand <paramref name="target"/>. Unterschiedliche oder überzählige lokale Dateien gehen zuvor an
    /// <paramref name="retire"/> (Papierkorb) oder werden, wenn sie nachweislich im Archivverlauf liegen, direkt ersetzt.
    /// </summary>
    public static async Task WriteLocalAsync(string root, CredentialFiles target, Func<string, Task>? retire, CancellationToken cancellation = default)
    {
        var folder = FolderPath(root);
        Directory.CreateDirectory(folder);
        ArchiveRepository.AssertNoLinks(folder);
        var local = ReadLocal(root);
        foreach (var path in local.Differences(target))
        {
            cancellation.ThrowIfCancellationRequested();
            var full = Resolve(folder, path);
            if (!File.Exists(full)) continue;
            if (retire != null) await retire(full); else File.Delete(full);
        }
        foreach (var (path, bytes) in target.Files)
        {
            var full = Resolve(folder, path);
            if (File.Exists(full) && File.ReadAllBytes(full).AsSpan().SequenceEqual(bytes)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            ArchiveRepository.AssertNoLinks(Path.GetDirectoryName(full)!);
            var temporary = Path.Combine(Path.GetDirectoryName(full)!, $".ablagelotse-{Guid.NewGuid():N}.partial");
            try { await File.WriteAllBytesAsync(temporary, bytes, CancellationToken.None); File.Move(temporary, full, true); }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }

    private static bool IsPartial(string relative) => Path.GetFileName(relative).StartsWith(".ablagelotse-", StringComparison.Ordinal) && relative.EndsWith(".partial", StringComparison.Ordinal);

    private static bool Valid(string name) =>
        name.StartsWith(Folder + "/", StringComparison.Ordinal) && name.Length > Folder.Length + 1 && ArchiveAreas.IsArchivePath(name);

    private static string Resolve(string folder, string relative)
    {
        if (!ArchiveAreas.IsArchivePath(Folder + "/" + relative)) throw new InvalidDataException("Unzulässiger Pfad in den Zugängen.");
        return Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));
    }

    private static IEnumerable<string> Parents(string path)
    {
        for (int i = path.IndexOf('/'); i > 0; i = path.IndexOf('/', i + 1)) yield return path[..i];
    }
}
