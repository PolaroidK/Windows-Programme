using System.IO;
using System.Text;
using Xunit;

namespace MDReadEdit.UnitTests;

public sealed class TextFileTests
{
    public static TheoryData<string> Kodierungen => new() { "utf-8", "utf-8-bom", "utf-16le-bom", "utf-16be-bom" };

    private static Encoding Kodierung(string name) => name switch
    {
        "utf-8" => new UTF8Encoding(false, true),
        "utf-8-bom" => new UTF8Encoding(true, true),
        "utf-16le-bom" => new UnicodeEncoding(false, true, true),
        _ => new UnicodeEncoding(true, true, true)
    };

    [Theory(DisplayName = "Speichern erhält Kodierung und BOM der vorhandenen Datei")]
    [MemberData(nameof(Kodierungen))]
    [Trait("Category", "Funktion:dateien")]
    public void KodierungUndBomBleibenErhalten(string name)
    {
        using var ordner = new TestOrdner();
        var pfad = ordner.Datei("Zeichen.md");
        var kodierung = Kodierung(name);
        File.WriteAllText(pfad, "Ältere Notiz\r\n", kodierung);

        var datei = TextFile.Read(pfad);
        TextFile.Save(pfad, "Grüße\r\n", datei.Encoding, datei.Digest);

        Assert.Equal(kodierung.GetPreamble().Concat(kodierung.GetBytes("Grüße\r\n")), File.ReadAllBytes(pfad));
    }

    [Fact(DisplayName = "Externe Änderungen und gesperrte Dateien werden nicht überschrieben und hinterlassen keine Transaktionsdatei")]
    [Trait("Category", "Funktion:dateien")]
    public void FremdeAenderungBleibtErhalten()
    {
        using var ordner = new TestOrdner();
        var pfad = ordner.Datei("Notiz.md");
        File.WriteAllText(pfad, "Eigener Stand");
        var vorher = TextFile.Read(pfad);
        File.WriteAllText(pfad, "Fremde Änderung");

        Assert.Throws<IOException>(() => TextFile.Save(pfad, "Nicht überschreiben", vorher.Encoding, vorher.Digest));
        Assert.Equal("Fremde Änderung", File.ReadAllText(pfad));

        var aktuell = TextFile.Read(pfad);
        using (new FileStream(pfad, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.ThrowsAny<IOException>(() => TextFile.Save(pfad, "Nicht überschreiben", aktuell.Encoding, aktuell.Digest));

        Assert.Equal("Fremde Änderung", File.ReadAllText(pfad));
        Assert.Empty(Directory.GetFiles(ordner.Pfad, ".*.tmp"));
    }
}
