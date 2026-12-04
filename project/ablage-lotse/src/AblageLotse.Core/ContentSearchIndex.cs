namespace AblageLotse.Core;

public sealed record SearchHit(ArchiveFile File, string Hint, int Rank);

/// <summary>Lokaler, begrenzter Index im Arbeitsspeicher. Geschützte Inhalte werden nicht indexiert.</summary>
public sealed class ContentSearchIndex
{
    private sealed record Indexed(long Size, DateTime Modified, string Text, bool Limited);
    private Dictionary<string, Indexed> contents = new(StringComparer.OrdinalIgnoreCase);
    public bool Limited { get; private set; }
    public string TextFor(ArchiveFile file) => FileFormats.IsSensitive(file.RelativePath) ? "" : contents.GetValueOrDefault(file.RelativePath)?.Text ?? "";

    public async Task UpdateAsync(IReadOnlyList<ArchiveFile> files, Func<string, CancellationToken, Task<ContentPreview>> read, CancellationToken cancellation = default)
    {
        var next = new Dictionary<string, Indexed>(StringComparer.OrdinalIgnoreCase);
        int remaining = 16_000_000;
        bool limited = false;
        try
        {
            foreach (var file in files)
            {
                cancellation.ThrowIfCancellationRequested();
                var ext = Path.GetExtension(file.Name);
                if (FileFormats.IsSensitive(file.RelativePath) || FileFormats.Images.Contains(ext) || FileFormats.Media.Contains(ext)) continue;
                if (!contents.TryGetValue(file.RelativePath, out var cached) || cached.Size != file.Size || cached.Modified != file.ModifiedUtc)
                {
                    try
                    {
                        ArchiveRepository.AssertNoLinks(file.FullPath);
                        var preview = await read(file.FullPath, cancellation);
                        cached = new(file.Size, file.ModifiedUtc, preview.Searchable ? preview.Text : "", preview.Limited);
                    }
                    // Ein unlesbares Dokument wird bis zu seiner nächsten Änderung übersprungen und hält den Index nicht auf.
                    catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException) { cached = new(file.Size, file.ModifiedUtc, "", true); }
                }
                if (cached.Text.Length > remaining) cached = cached with { Text = "", Limited = true };
                remaining -= cached.Text.Length; next[file.RelativePath] = cached; limited |= cached.Limited;
            }
            cancellation.ThrowIfCancellationRequested();
            contents = next; Limited = limited;
        }
        catch (OperationCanceledException)
        {
            // Bereits gelesene Dokumente bleiben erhalten und werden beim nächsten Lauf nicht erneut geöffnet.
            var merged = new Dictionary<string, Indexed>(contents, StringComparer.OrdinalIgnoreCase);
            foreach (var item in next) merged[item.Key] = item.Value;
            contents = merged;
            throw;
        }
    }

    public IReadOnlyList<SearchHit> Search(IReadOnlyList<ArchiveFile> files, string query, string folder = "")
    {
        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var hits = new List<SearchHit>();
        foreach (var file in files)
        {
            if (folder.Length > 0 && !file.RelativePath.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase)) continue;
            var metadata = file.RelativePath + " " + file.Type;
            var content = FileFormats.IsSensitive(file.RelativePath) ? "" : contents.GetValueOrDefault(file.RelativePath)?.Text ?? "";
            bool Has(string text, string word) => text.Contains(word, StringComparison.CurrentCultureIgnoreCase);
            if (!words.All(word => Has(metadata, word) || content.Contains(word, StringComparison.OrdinalIgnoreCase))) continue;
            int rank = words.All(word => Has(file.Name, word)) ? 0 : words.All(word => Has(metadata, word)) ? 1 : 2;
            var position = words.Select(word => content.IndexOf(word, StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0).DefaultIfEmpty(-1).Min();
            string hint = FileFormats.IsSensitive(file.RelativePath) ? "Zugang · nur über den Namen gefunden, öffnet extern" : rank < 2 || position < 0 ? "Name oder Ordner" : "Inhalt: " + content[Math.Max(0, position - 35)..Math.Min(content.Length, position + 110)].Replace('\r', ' ').Replace('\n', ' ');
            hits.Add(new(file, hint, rank));
        }
        return hits.OrderBy(h => h.Rank).ThenBy(h => h.File.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
}
