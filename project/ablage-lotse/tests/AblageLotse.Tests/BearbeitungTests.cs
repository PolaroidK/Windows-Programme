using System.Text;
using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Interne Textbearbeitung.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "bearbeitung")]
public sealed class BearbeitungTests
{
    [Fact(DisplayName = "Textbearbeitung erhält Kodierung, Zeilenenden und fremde Änderungen")]
    public async Task TextbearbeitungErhaeltKodierungZeilenendenUndFremdeAenderungen()
    {
        var archive = NewArchive("edit"); Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        foreach (var (name, bytes, expected) in new[]
        {
            ("utf8.md", "Grüße\nEins"u8.ToArray(), "Grüße\nEins\nZwei"u8.ToArray()),
            ("bom.txt", new UTF8Encoding(true).GetPreamble().Concat("ä\r\n"u8.ToArray()).ToArray(), new UTF8Encoding(true).GetPreamble().Concat("ä\r\n\r\nZwei"u8.ToArray()).ToArray()),
            ("ansi.ini", Encoding.GetEncoding(1252).GetBytes("ö=ß"), Encoding.GetEncoding(1252).GetBytes("ö=ß\r\nZwei")),
            ("utf16.txt", Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("Grün")).ToArray(), Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("Grün\r\nZwei")).ToArray())
        })
        {
            var relative = "Radio/" + name; File.WriteAllBytes(archive.Resolve(relative), bytes);
            var document = await archive.LoadTextAsync(relative);
            document = await archive.SaveTextAsync(relative, document, document.Text);
            Pruefe(File.ReadAllBytes(archive.Resolve(relative)).SequenceEqual(bytes), name + " wurde ohne Änderung verändert");
            await archive.SaveTextAsync(relative, document, document.Text + "\r\nZwei");
            Pruefe(File.ReadAllBytes(archive.Resolve(relative)).SequenceEqual(expected), name + " falsch gespeichert");
        }
        var path = archive.Resolve("Radio/utf8.md"); var loaded = await archive.LoadTextAsync("Radio/utf8.md");
        File.WriteAllText(path, "Fremde Änderung");
        await Abgelehnt<DocumentConflictException>(() => archive.SaveTextAsync("Radio/utf8.md", loaded, "Meine Fassung"));
        var copy = await archive.SaveTextCopyAsync("Radio/utf8.md", loaded, "Meine Fassung");
        Pruefe(File.ReadAllText(path) == "Fremde Änderung" && File.ReadAllText(archive.Resolve(copy)) == "Meine Fassung");
        Pruefe(!Directory.EnumerateFiles(Path.GetDirectoryName(path)!, ".ablagelotse-*.partial").Any());
        File.WriteAllBytes(archive.Resolve("Radio/binär.txt"), [0, 1, 2]); await Abgelehnt<InvalidDataException>(() => archive.LoadTextAsync("Radio/binär.txt"));
        Pruefe(!TextDocument.CanEdit("Knuddels/Zugangsdaten.md", 1) && !TextDocument.CanEdit("a.exe", 1));
    }
}
