using System.IO;
using System.Text;
using Xunit;

namespace MDReadEdit.UnitTests;

public sealed class GrundtestTests
{
    [Fact(DisplayName = "Markdown-Datei wird geöffnet, geändert, gespeichert, dargestellt und nach erneutem Laden unverändert gelesen")]
    [Trait("Category", "Grundtest")]
    public void DokumentUeberstehtSpeichernUndNeuladen()
    {
        using var ordner = new TestOrdner();
        var pfad = ordner.Datei("Notiz.md");
        var kodierung = new UTF8Encoding(true, true);
        File.WriteAllText(pfad, "# Notiz\n\n- [ ] Offen\n", kodierung);

        // Kernaktion: öffnen, bearbeiten, speichern und im Reader darstellen.
        var geoeffnet = TextFile.Read(pfad);
        var geaendert = geoeffnet.Text + "- [x] Erledigt: ä ö ü ß\n";
        var digest = TextFile.Save(pfad, geaendert, geoeffnet.Encoding, geoeffnet.Digest);
        var html = new MarkdownDocumentRenderer(pfad, new Dictionary<string, Uri>(), "mdreadedit.invalid").Render(geaendert);
        Assert.Contains("<h1", html);
        Assert.Contains("Erledigt: ä ö ü ß", html);

        // „Neustart“: dieselbe Datei frisch laden; Inhalt, Kodierung samt BOM und Prüfsumme bleiben erhalten.
        var neuGeladen = TextFile.Read(pfad);
        Assert.Equal(geaendert, neuGeladen.Text);
        Assert.Equal(digest, neuGeladen.Digest);
        Assert.Equal(kodierung.GetPreamble(), File.ReadAllBytes(pfad)[..3]);
        TextFile.Save(pfad, neuGeladen.Text + "Weiter.\n", neuGeladen.Encoding, neuGeladen.Digest);
        Assert.EndsWith("Weiter.\n", TextFile.Read(pfad).Text);
    }
}
