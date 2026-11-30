using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using SharpCompress.Archives;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace AblageLotse.Core;

public sealed record ContentPreview(string Text, string Format, bool Limited = false, bool Searchable = true);

/// <summary>Liest nur begrenzte Vorschauen. Dokumente und Archivdateien werden niemals ausgeführt oder entpackt.</summary>
public static class ContentReader
{
    public const int MaxCharacters = 120_000;
    private const int MaxInputBytes = 32 * 1024 * 1024;

    public static ContentPreview Read(string path, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (FileFormats.IsSensitive(path)) return new("Geschützter Inhalt. Bitte extern öffnen.", "Geschützt", Searchable: false);
        var info = new FileInfo(path);
        if (info.Length > MaxInputBytes) return new("Zu groß für die Vorschau. Bitte extern öffnen.", FileFormats.Kind(path), true, false);
        var ext = info.Extension.ToLowerInvariant();
        try
        {
            if (ext == ".pdf")
            {
                using var pdf = PdfDocument.Open(path);
                var text = new StringBuilder();
                for (var i = 1; i <= Math.Min(pdf.NumberOfPages, 20) && text.Length < MaxCharacters; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    text.AppendLine($"── Seite {i} ──").AppendLine(ContentOrderTextExtractor.GetText(pdf.GetPage(i)));
                }
                if (string.IsNullOrWhiteSpace(Regex.Replace(text.ToString(), @"── Seite \d+ ──", "")))
                    return new("Kein lesbarer Text gefunden. Bitte die PDF extern öffnen.", "PDF", Searchable: false);
                return Limit(text.ToString(), "PDF · Textvorschau", pdf.NumberOfPages > 20);
            }
            if (FileFormats.Packages.Contains(ext)) return ReadDocumentPackage(path, cancellation);
            if (FileFormats.Archives.Contains(ext))
            {
                using var archive = ArchiveFactory.Open(path);
                var text = new StringBuilder();
                int count = 0;
                foreach (var entry in archive.Entries)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (count++ >= 300) break;
                    text.AppendLine($"{entry.Key}  ({entry.Size:N0} B)");
                    if (text.Length >= MaxCharacters) break;
                }
                return Limit(text.ToString(), "Archiv · Inhaltsverzeichnis", count > 300);
            }
            if (FileFormats.Images.Contains(ext) || FileFormats.Media.Contains(ext))
                return new("Bitte mit einem passenden Programm öffnen.", FileFormats.Kind(path), Searchable: false);
            // Auch unbekannte Endungen und Dateien ohne Endung erhalten eine begrenzte Textprüfung.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var bytes = new byte[(int)Math.Min(stream.Length, 512 * 1024)];
            int used = 0, n;
            while (used < bytes.Length && (n = stream.Read(bytes, used, bytes.Length - used)) > 0) used += n;
            bytes = bytes[..used];
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            string decoded;
            if (bytes.AsSpan().StartsWith(new byte[] { 0xff, 0xfe })) decoded = Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            else if (bytes.AsSpan().StartsWith(new byte[] { 0xfe, 0xff })) decoded = Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            else
            {
                if (bytes.Count(b => b == 0 || b < 8) > Math.Max(0, bytes.Length / 100)) return new("Keine Vorschau verfügbar. Bitte extern öffnen.", FileFormats.Kind(path), Searchable: false);
                try { decoded = new UTF8Encoding(false, true).GetString(bytes); }
                catch (DecoderFallbackException) { decoded = Encoding.GetEncoding(1252).GetString(bytes); }
            }
            return Limit(decoded.TrimStart('\uFEFF'), FileFormats.Text.Contains(ext) ? "Textvorschau" : "Erkannter Text", info.Length > bytes.Length);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Parsermeldungen können Dokumentauszüge enthalten und werden deshalb nicht übernommen.
            return new("Keine Vorschau verfügbar. Bitte extern öffnen.", FileFormats.Kind(path), Searchable: false);
        }
    }

    private static ContentPreview ReadDocumentPackage(string path, CancellationToken cancellation)
    {
        using var archive = ZipFile.OpenRead(path);
        var text = new StringBuilder();
        long readBudget = 4 * 1024 * 1024;
        int count = 0;
        foreach (var entry in archive.Entries)
        {
            cancellation.ThrowIfCancellationRequested();
            var name = entry.FullName;
            bool relevant = name == "word/document.xml" || name == "xl/sharedStrings.xml" || name == "content.xml" ||
                (name.StartsWith("xl/worksheets/", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal)) ||
                (name.StartsWith("ppt/slides/slide", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal)) ||
                (Path.GetExtension(path).Equals(".epub", StringComparison.OrdinalIgnoreCase) && new[] { ".xhtml", ".html", ".htm" }.Contains(Path.GetExtension(name)));
            if (!relevant) continue;
            if (count++ >= 100 || entry.Length > 1024 * 1024 || entry.Length > readBudget) continue;
            readBudget -= entry.Length;
            using var entryStream = entry.Open();
            using var reader = XmlReader.Create(entryStream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1024 * 1024 });
            while (reader.Read() && text.Length < MaxCharacters)
            {
                cancellation.ThrowIfCancellationRequested();
                if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA) text.Append(reader.Value).Append(' ');
                if (reader.NodeType == XmlNodeType.EndElement && reader.LocalName is "p" or "row" or "tr" or "h1" or "h2") text.AppendLine();
            }
            if (text.Length >= MaxCharacters) break;
            text.AppendLine();
        }
        if (text.Length == 0) return new("Kein lesbarer Text gefunden. Bitte extern öffnen.", "Office / E-Book", Searchable: false);
        return Limit(text.ToString(), "Office / E-Book · Textauszug", count >= 100 || readBudget <= 0);
    }

    private static ContentPreview Limit(string text, string format, bool limited = false) =>
        new(text.Length > MaxCharacters ? text[..MaxCharacters] + "\n[Vorschau gekürzt]" : text, format, limited || text.Length > MaxCharacters);
}
