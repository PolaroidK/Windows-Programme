namespace AblageLotse.Core;

/// <summary>Bestand für die Duplikatprüfung eines Imports. Wird einmal je Stapel aufgebaut und danach fortgeschrieben.</summary>
public sealed class ImportCatalog
{
    private readonly Dictionary<long, List<ArchiveFile>> bySize = [];
    public ImportCatalog(IEnumerable<ArchiveFile> files) { foreach (var file in files) Add(file); }
    public IEnumerable<ArchiveFile> Candidates(long size) => bySize.TryGetValue(size, out var files) ? files.Where(f => File.Exists(f.FullPath)) : [];
    public void Add(ArchiveFile file)
    {
        if (!bySize.TryGetValue(file.Size, out var files)) bySize[file.Size] = files = [];
        files.Add(file);
    }
}
