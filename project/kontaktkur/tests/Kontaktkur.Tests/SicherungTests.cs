using System.Text;
using Kontaktkur.Core.Kontakte;
using Kontaktkur.Core.Protokoll;
using Kontaktkur.Core.Sicherung;
using Kontaktkur.Tests.Hilfen;
using Xunit;

namespace Kontaktkur.Tests;

/// <summary>Stufe 3, Einheit sicherung: Sicherung, VCF-Export und Wiederherstellung fehlender Kontakte.</summary>
public sealed class SicherungTests : IDisposable
{
    private readonly TestOrdner _ordner = new();

    [Fact(DisplayName = "Eine Sicherung liegt als JSON und VCF vor und liest sich vollständig zurück")]
    [Trait("Category", "Funktion:sicherung")]
    public void AnlegenUndLaden()
    {
        var sicherungen = new Sicherungen(_ordner.Daten);
        var erste = sicherungen.Anlegen(Beispielkontakte.Stand(), "Testgerät");
        var zweite = sicherungen.Anlegen(Beispielkontakte.Stand(), "Testgerät");

        Assert.NotEqual(erste.Pfad, zweite.Pfad);
        Assert.True(File.Exists(Path.ChangeExtension(erste.Pfad, ".vcf")));
        Assert.Equal(2, sicherungen.Auflisten().Count);
        var geladen = Sicherungen.Laden(erste.Pfad);
        Assert.Equal(Beispielkontakte.Rohkontakte().Count, geladen.Rohkontakte.Count);
        Assert.Equal(Beispielkontakte.Rohkontakte()[1].Daten[2].Werte["data1"], geladen.Rohkontakte[1].Daten[2].Werte["data1"]);
        Assert.Empty(Directory.EnumerateFiles(_ordner.Daten.Sicherungen, "*.tmp"));
    }

    [Fact(DisplayName = "Die VCF maskiert Sonderzeichen, faltet lange Zeilen ohne Zeichen zu teilen und lässt WhatsApp aus")]
    [Trait("Category", "Funktion:sicherung")]
    public void VcfNachRfc()
    {
        var notiz = string.Concat(Enumerable.Repeat("Grüße; viele, ", 10));
        var roh = new Rohkontakt(1, 1, "com.google", "a@example.com", 1, true, false,
        [
            new Datenzeile(1, Mimetypen.Name, new Dictionary<string, string?> { ["data1"] = "Jörg Ähre", ["data2"] = "Jörg", ["data3"] = "Ähre" }, true),
            new Datenzeile(2, Mimetypen.Notiz, new Dictionary<string, string?> { ["data1"] = notiz }, false),
        ]);
        var whatsapp = Beispielkontakte.Rohkontakte().Single(r => r.KontoTyp == "com.whatsapp");
        var vcf = VcfExport.Erzeugen([roh, whatsapp], Beispielkontakte.Konten(), Beispielkontakte.Gruppen());

        Assert.Single(vcf.Split("BEGIN:VCARD")[1..]);
        Assert.Contains("N:Ähre;Jörg;;;", vcf, StringComparison.Ordinal);
        Assert.All(vcf.Split("\r\n"), zeile => Assert.True(Encoding.UTF8.GetByteCount(zeile) <= 75, zeile));
        var entfaltet = vcf.Replace("\r\n ", "", StringComparison.Ordinal);
        Assert.Contains("NOTE:" + VcfExport.Maskieren(notiz), entfaltet, StringComparison.Ordinal);
        Assert.Contains("Grüße\\; viele\\,", entfaltet, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "Die Wiederherstellung legt nur fehlende Kontakte im ursprünglichen Konto an, einmal und ohne zu löschen")]
    [Trait("Category", "Funktion:sicherung")]
    public void FehlendeWiederherstellen()
    {
        var sicherung = new Sicherungsstand(1, DateTimeOffset.Now, "Testgerät", Beispielkontakte.Konten(), Beispielkontakte.Gruppen(), Beispielkontakte.Rohkontakte());
        var heute = Beispielkontakte.Rohkontakte().Where(r => r.Id is not (3 or 5)).ToList();
        var stand = new Arbeitsstand(new KontakteAntwort("1", Beispielkontakte.Konten(), Beispielkontakte.Gruppen(), heute));

        var ergebnis = Wiederherstellung.Vorbereiten(stand, sicherung, null);
        var nochmal = Wiederherstellung.Vorbereiten(stand, sicherung, null);
        var plan = Aenderungsplan.Erstellen(stand).Pakete.SelectMany(p => p).ToList();

        Assert.Equal(1, ergebnis.Wiederhergestellt);
        Assert.Equal(0, nochmal.Wiederhergestellt);
        var angelegt = Assert.IsType<RohkontaktAnlegen>(Assert.Single(plan));
        Assert.Equal("vnd.sec.contact.phone", angelegt.KontoTyp);
        Assert.True(angelegt.Favorit);
    }

    [Fact(DisplayName = "Fehlt das ursprüngliche Konto, wird ins Ersatzkonto wiederhergestellt oder der Kontakt gemeldet")]
    [Trait("Category", "Funktion:sicherung")]
    public void Ersatzkonto()
    {
        var sicherung = new Sicherungsstand(1, DateTimeOffset.Now, "Testgerät", Beispielkontakte.Konten(), Beispielkontakte.Gruppen(), Beispielkontakte.Rohkontakte());
        var ohneSamsung = Beispielkontakte.Konten().Where(k => k.KontoTyp != Beispielkontakte.Samsung.Typ).ToList();
        var heute = Beispielkontakte.Rohkontakte().Where(r => r.Id != 6).ToList();

        var ohneErsatz = new Arbeitsstand(new KontakteAntwort("1", ohneSamsung, Beispielkontakte.Gruppen(), heute));
        Assert.Equal(new Wiederherstellung.Ergebnis(0, 1), Wiederherstellung.Vorbereiten(ohneErsatz, sicherung, null));

        var mitErsatz = new Arbeitsstand(new KontakteAntwort("1", ohneSamsung, Beispielkontakte.Gruppen(), heute));
        Assert.Equal(new Wiederherstellung.Ergebnis(1, 0), Wiederherstellung.Vorbereiten(mitErsatz, sicherung, Beispielkontakte.Google));
        Assert.Equal("com.google", Assert.IsType<RohkontaktAnlegen>(Aenderungsplan.Erstellen(mitErsatz).Pakete.Single().Single()).KontoTyp);
    }

    public void Dispose() => _ordner.Dispose();
}
