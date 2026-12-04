using System.IO.Compression;
using System.Text;
using AblageLotse.Core;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Textauszüge und Vorschau unterstützter Formate.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "dokumente")]
public sealed class DokumentTests
{
    [Theory(DisplayName = "Dokumentauszug aus Office- und E-Book-Paketen")]
    [InlineData(".docx", "word/document.xml")]
    [InlineData(".xlsx", "xl/sharedStrings.xml")]
    [InlineData(".pptx", "ppt/slides/slide1.xml")]
    [InlineData(".odt", "content.xml")]
    [InlineData(".ods", "content.xml")]
    [InlineData(".odp", "content.xml")]
    [InlineData(".epub", "OEBPS/chapter.xhtml")]
    public void Dokumentauszug(string extension, string entry)
    {
        var path = Path.Combine(NewDirectory("office"), "Dokument" + extension);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create)) { using var writer = new StreamWriter(zip.CreateEntry(entry).Open()); writer.Write("<document><p>Handbuch zum Nachschlagen</p></document>"); }
        Pruefe(ContentReader.Read(path).Text.Contains("Handbuch zum Nachschlagen"));
    }

    [Fact(DisplayName = "UTF-16 und unbekannte Textendung")]
    public Task UTF16UndUnbekannteTextendung()
    {
        var file = Source("Text.neu", Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("Schöne Grüße")).ToArray());
        Pruefe(ContentReader.Read(file).Text == "Schöne Grüße"); return Done();
    }

    [Fact(DisplayName = "Binärformat ohne Textvorschau")]
    public Task BinaerformatOhneTextvorschau()
    {
        var preview = ContentReader.Read(Source("Datei.neu", [0, 0, 0, 1, 2, 3, 4])); Pruefe(preview.Text.Length > 0 && !preview.Text.Any(c => c < 8)); return Done();
    }

    [Fact(DisplayName = "PDF-Textauswertung")]
    public Task PDFTextauswertung()
    {
        var builder = new PdfDocumentBuilder(); var page = builder.AddPage(200, 200);
        var font = builder.AddStandard14Font(Standard14Font.Helvetica); page.AddText("Synthetic manual", 12, new PdfPoint(10, 100), font);
        var file = Source("Test.pdf", builder.Build()); Pruefe(ContentReader.Read(file).Text.Contains("Synthetic manual")); return Done();
    }

    [Fact(DisplayName = "Archivvorschau ohne Entpacken")]
    public Task ArchivvorschauOhneEntpacken()
    {
        var dir = NewDirectory("zip"); var path = Path.Combine(dir, "Archiv.zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create)) { using var writer = new StreamWriter(zip.CreateEntry("../niemals-entpacken.txt").Open()); writer.Write("Test"); }
        var preview = ContentReader.Read(path); Pruefe(preview.Text.Contains("niemals-entpacken.txt")); Pruefe(!File.Exists(Path.Combine(Wurzel, "niemals-entpacken.txt"))); return Done();
    }

    [Fact(DisplayName = "Beschädigte Dokumente behalten Fallback")]
    public Task BeschaedigteDokumenteBehaltenFallback()
    {
        var preview = ContentReader.Read(Source("Kaputt.pdf", [1, 2, 3])); Pruefe(preview.Format == "PDF" && preview.Text.Length > 0); return Done();
    }
}
