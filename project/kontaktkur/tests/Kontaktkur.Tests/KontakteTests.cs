using Kontaktkur.Core.Kontakte;
using Kontaktkur.Core.Protokoll;
using Kontaktkur.Core.Sicherung;
using Kontaktkur.Core.Verbindung;
using Kontaktkur.Tests.Hilfen;
using Xunit;

namespace Kontaktkur.Tests;

/// <summary>Stufe 3, Einheit kontakte: Umzug, Dubletten, Zusammenführen, Änderungsplan und Konflikte.</summary>
public sealed class KontakteTests : IDisposable
{
    private readonly TestOrdner _ordner = new();
    private readonly Telefonnummern _nummern = new();

    private static Arbeitsstand Stand() => new(Beispielkontakte.Stand());

    [Fact(DisplayName = "Neue Gruppen kommen zuerst, Mitglieder erhalten danach die echte Kennung, gelöschte Gruppen zuletzt")]
    [Trait("Category", "Funktion:kontakte")]
    public async Task GruppenAnlegenUmbenennenLoeschen()
    {
        var app = new TestApp(Beispielkontakte.Konten(), Beispielkontakte.Rohkontakte());
        var kopplungen = new Kopplungen(_ordner.Daten);
        var zertifikat = ServerZertifikat.LadenOderErzeugen(_ordner.Daten);
        var geoeffnet = new TaskCompletionSource<Sitzung>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new KontaktkurServer(zertifikat, kopplungen, "Test-PC", "Kontaktkur Test");
        server.SitzungGeoeffnet += (s, _) => geoeffnet.TrySetResult(s);
        server.Starten(System.Net.IPAddress.Loopback, 0);
        Assert.IsType<Gekoppelt>(await app.VerbindenAsync(server.Port, ServerZertifikat.Fingerabdruck(zertifikat), kopplungen.CodeErzeugen()));
        var sitzung = await geoeffnet.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var stand = new Arbeitsstand(await sitzung.KontakteLesenAsync());
        var verein = stand.GruppeAnlegen(Beispielkontakte.Google, "  Verein ");
        var anna = stand.Rohkontakte.Single(r => r.Id == 1);
        Gruppenzuordnung.Setzen(anna, verein, true);
        stand.GruppeUmbenennen(stand.Gruppen.Single(g => g.Id == 2), "Verwandte");
        stand.GruppeLoeschen(stand.Gruppen.Single(g => g.Id == 4));
        var plan = Aenderungsplan.Erstellen(stand);

        Assert.Equal(3, plan.Pakete.Count);
        Assert.Equal([typeof(GruppeAnlegen), typeof(GruppeUmbenennen)], plan.Pakete[0].Select(a => a.GetType()));
        Assert.Equal(new GruppeLoeschen(4), Assert.Single(plan.Pakete[^1]));
        Assert.Contains(plan.Eintraege, e => e.Person == "Gruppe „Verein“" && e.Beschreibung == "anlegen");

        var ergebnis = await Uebertragung.AusfuehrenAsync(sitzung, stand, plan, new Sicherungen(_ordner.Daten));

        Assert.True(ergebnis.Vollstaendig);
        var neu = Assert.Single(app.Gruppen, g => g.Titel == "Verein");
        Assert.True(neu.Id > 0);
        Assert.Contains(app.Bestand.Single(r => r.Id == 1).Daten, d => d.Mimetyp == Mimetypen.Gruppe && d.Werte["data1"] == neu.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("Verwandte", app.Gruppen.Single(g => g.Id == 2).Titel);
        Assert.DoesNotContain(app.Gruppen, g => g.Id == 4);
        Assert.DoesNotContain(app.Bestand.Single(r => r.Id == 3).Daten, d => d.Mimetyp == Mimetypen.Gruppe);
        await app.DisposeAsync();
    }

    [Fact(DisplayName = "Systemgruppen bleiben unverändert, Namen sind eindeutig, und eine verworfene neue Gruppe verliert ihre Mitglieder")]
    [Trait("Category", "Funktion:kontakte")]
    public void GruppenRegeln()
    {
        var stand = Stand();
        var meine = stand.Gruppen.Single(g => g.Id == 1);
        Assert.Throws<InvalidOperationException>(() => stand.GruppeUmbenennen(meine, "Alle"));
        Assert.Throws<InvalidOperationException>(() => stand.GruppeLoeschen(meine));
        Assert.Throws<InvalidOperationException>(() => stand.GruppeAnlegen(Beispielkontakte.Google, "familie"));
        Assert.Throws<InvalidOperationException>(() => stand.GruppeAnlegen(Beispielkontakte.Google, "   "));
        Assert.Throws<InvalidOperationException>(() => stand.GruppeAnlegen(Beispielkontakte.WhatsApp, "Chat"));

        var neu = stand.GruppeAnlegen(Beispielkontakte.Google, "Sport");
        var anna = stand.Rohkontakte.Single(r => r.Id == 1);
        Gruppenzuordnung.Setzen(anna, neu, true);
        stand.GruppeLoeschen(neu);

        Assert.False(Gruppenzuordnung.IstMitglied(anna, neu));
        Assert.True(Aenderungsplan.Erstellen(stand).Leer);
    }

    [Fact(DisplayName = "Die Favoritengruppe erscheint nicht zur Auswahl, auch ohne Systemkennung")]
    [Trait("Category", "Funktion:kontakte")]
    public void FavoritengruppeVerborgen()
    {
        var gruppen = Beispielkontakte.Gruppen().Append(new Gruppe(9, Beispielkontakte.Google.Typ, Beispielkontakte.Google.Name, Gruppenzuordnung.FavoritenTitel, null)).ToList();
        var stand = new Arbeitsstand(new KontakteAntwort("1", Beispielkontakte.Konten(), gruppen, Beispielkontakte.Rohkontakte()));

        var waehlbar = Gruppenzuordnung.Waehlbar(stand, Beispielkontakte.Google).Select(g => g.Id).ToList();

        Assert.Equal([1, 2], waehlbar);
    }

    [Fact(DisplayName = "Die Kontaktliste zeigt Konten kurz und jede Nummer nur einmal")]
    [Trait("Category", "Funktion:kontakte")]
    public void ListenzeileKurz()
    {
        var stand = Stand();
        var anna = stand.Personen().Single(p => p.Id == 1);
        var zeile = new Kontaktkur.ViewModels.PersonZeile(anna, k => Kontobeschriftung.Text(stand, k), k => Kontobeschriftung.Kurz(stand, k), _nummern);

        Assert.Equal("+49 30 1234567", zeile.Nummern);
        Assert.Equal("Google · Gerät", zeile.Konten);
        Assert.Contains("Google (erika@example.com)", zeile.KontenAusfuehrlich);
        Assert.Contains("030 1234567", zeile.Suchtext);
    }

    [Fact(DisplayName = "Zwei Konten gleicher Art bleiben auch in der Kurzform unterscheidbar")]
    [Trait("Category", "Funktion:kontakte")]
    public void KurzformMehrdeutig()
    {
        var zweites = new KontoSchluessel("com.google", "max@example.com");
        var konten = Beispielkontakte.Konten().Append(new Konto(zweites.Typ, zweites.Name, "Google", true)).ToList();
        var stand = new Arbeitsstand(new KontakteAntwort("1", konten, Beispielkontakte.Gruppen(), Beispielkontakte.Rohkontakte()));

        Assert.Equal("Google (max@example.com)", Kontobeschriftung.Kurz(stand, zweites));
        Assert.Equal("Gerät", Kontobeschriftung.Kurz(stand, Beispielkontakte.Geraet));
    }

    [Fact(DisplayName = "Der Umzug nach Google führt Kopien zusammen, übernimmt fehlende Angaben und lässt WhatsApp unberührt")]
    [Trait("Category", "Funktion:kontakte")]
    public void UmzugNachGoogle()
    {
        var stand = Stand();
        new Zusammenfuehrung(stand, _nummern).AlleUmziehen(Beispielkontakte.Google);
        var plan = Aenderungsplan.Erstellen(stand);
        var alle = plan.Pakete.SelectMany(p => p).ToList();

        // Anna: vorhandener Google-Rohkontakt 1 erhält die Notiz, die gleiche Nummer nicht doppelt; Kopie 2 wird gelöscht.
        var anna = Assert.Single(alle.OfType<RohkontaktAendern>(), a => a.RohkontaktId == 1);
        Assert.Equal([Core.Kontakte.Mimetypen.Notiz], anna.Hinzufuegen!.Select(h => h.Mimetyp));
        Assert.Contains(alle.OfType<RohkontaktLoeschen>(), l => l.RohkontaktId == 2 && l.ErwarteteVersion == 1);
        // Bernd wird in Google neu angelegt, bleibt Favorit; Dieter aus dem Samsung-Konto ebenso.
        var angelegt = alle.OfType<RohkontaktAnlegen>().ToList();
        Assert.Equal(2, angelegt.Count);
        Assert.All(angelegt, a => Assert.Equal(("com.google", "erika@example.com"), (a.KontoTyp, a.KontoName)));
        Assert.Contains(angelegt, a => a.Favorit && a.Daten.Any(d => d.Werte["data1"] == "bernd@example.org"));
        // Das Foto der gelöschten Kopie 2 übernimmt der Google-Kontakt; neue Kontakte ohne Fotoquelle übernehmen keines.
        Assert.Equal(2, anna.FotoVon);
        Assert.All(angelegt, a => Assert.Null(a.FotoVon));
        Assert.DoesNotContain(alle, a => a is RohkontaktAendern { RohkontaktId: 5 } or RohkontaktLoeschen { RohkontaktId: 5 });
        Assert.Equal(new long[] { 2, 3, 6 }, alle.OfType<RohkontaktLoeschen>().Select(l => l.RohkontaktId).Order());
    }

    [Fact(DisplayName = "Anlegen im Zielkonto und Löschen der Kopien einer Person stehen im selben Paket")]
    [Trait("Category", "Funktion:kontakte")]
    public void PaketeTrennenKeinePerson()
    {
        var konten = Beispielkontakte.Konten();
        var roh = Enumerable.Range(1, 150).Select(i => new Rohkontakt(i, i, "vnd.sec.contact.phone", "vnd.sec.contact.phone", 1, false, false,
            [new Datenzeile(1000 + i, Core.Kontakte.Mimetypen.Name, new Dictionary<string, string?> { ["data1"] = $"Person {i}" }, false)])).ToList();
        var stand = new Arbeitsstand(new KontakteAntwort("1", konten, Beispielkontakte.Gruppen(), roh));
        new Zusammenfuehrung(stand, _nummern).AlleUmziehen(Beispielkontakte.Google);
        var plan = Aenderungsplan.Erstellen(stand);

        Assert.Equal(300, plan.Anzahl);
        Assert.All(plan.Pakete, p => Assert.True(p.Count <= Aenderungsplan.HoechstePaketgroesse));
        Assert.All(plan.Pakete, p => Assert.Equal(p.OfType<RohkontaktAnlegen>().Count(), p.OfType<RohkontaktLoeschen>().Count()));
    }

    [Fact(DisplayName = "Kontakte mit vielen Angaben verteilen sich auf Pakete mit höchstens Gewicht 250")]
    [Trait("Category", "Funktion:kontakte")]
    public void PaketgewichtBleibtImRahmen()
    {
        var konten = Beispielkontakte.Konten();
        var datenId = 10_000L;
        var roh = Enumerable.Range(1, 60).Select(i => new Rohkontakt(i, i, "vnd.sec.contact.phone", "vnd.sec.contact.phone", 1, false, false,
            [
                new Datenzeile(datenId++, Core.Kontakte.Mimetypen.Name, new Dictionary<string, string?> { ["data1"] = $"Person {i}" }, false),
                .. Enumerable.Range(0, 8).Select(n => new Datenzeile(datenId++, Core.Kontakte.Mimetypen.Telefon,
                    new Dictionary<string, string?> { ["data1"] = $"+49 30 {i:000}{n:000}", ["data2"] = "2" }, false)),
            ])).ToList();
        var stand = new Arbeitsstand(new KontakteAntwort("1", konten, Beispielkontakte.Gruppen(), roh));
        new Zusammenfuehrung(stand, _nummern).AlleUmziehen(Beispielkontakte.Google);
        var plan = Aenderungsplan.Erstellen(stand);

        Assert.Equal(120, plan.Anzahl);
        Assert.True(plan.Pakete.Count > 1);
        Assert.All(plan.Pakete, p => Assert.InRange(p.Sum(Aenderungsplan.Gewicht), 1, Aenderungsplan.HoechstesPaketgewicht));
    }

    [Fact(DisplayName = "Dieselbe Person mit anders geschriebener Nummer wird als Dublette erkannt und vollständig zusammengeführt")]
    [Trait("Category", "Funktion:kontakte")]
    public void DubletteFindenUndZusammenfuehren()
    {
        var stand = Stand();
        var dubletten = new DublettenSuche(_nummern).Suchen(stand);
        Assert.Equal(2, dubletten.Count);
        var dublette = Assert.Single(dubletten, d => d.Personen.Count == 2);
        Assert.Equal([4L, 5L], dublette.Personen.Select(p => p.Id).Order());
        Assert.Contains(dublette.Gruende, g => g.StartsWith("gleiche Nummer", StringComparison.Ordinal));

        var ziel = new Zusammenfuehrung(stand, _nummern).Zusammenfuehren([.. dublette.Personen.Select(p => p.Id)], Beispielkontakte.Google)!;
        Assert.Equal(7, ziel.Id);
        Assert.Equal("Dieter Test", Felder.Anzeigename(ziel.Daten.Single(d => d.Mimetyp == Core.Kontakte.Mimetypen.Name)));
        Assert.Single(ziel.Daten, d => d.Mimetyp == Core.Kontakte.Mimetypen.Telefon);
        Assert.DoesNotContain(new DublettenSuche(_nummern).Suchen(stand), d => d.Personen.Count == 2);
        var plan = Aenderungsplan.Erstellen(stand);
        Assert.Contains(plan.Pakete.SelectMany(p => p), a => a is RohkontaktLoeschen { RohkontaktId: 6 });
    }

    [Fact(DisplayName = "Eine von Android verknüpfte Person mit mehreren beschreibbaren Einträgen wird als Dublette angeboten")]
    [Trait("Category", "Funktion:kontakte")]
    public void VerknuepfteKopienWerdenAngeboten()
    {
        var stand = Stand();
        var anna = Assert.Single(new DublettenSuche(_nummern).Suchen(stand), d => d.Personen.Count == 1);
        Assert.Equal(1L, anna.Personen[0].Id);
        Assert.Contains("2 Einträge derselben Person", anna.Gruende);

        var ziel = new Zusammenfuehrung(stand, _nummern).Zusammenfuehren([1L], Beispielkontakte.Google)!;
        Assert.Equal(1L, ziel.Id);
        Assert.Contains(ziel.Daten, d => d.Mimetyp == Core.Kontakte.Mimetypen.Notiz);
        Assert.Single(ziel.Daten, d => d.Mimetyp == Core.Kontakte.Mimetypen.Telefon);
        Assert.DoesNotContain(new DublettenSuche(_nummern).Suchen(stand), d => d.Personen.Any(p => p.Id == 1));
        // Clara besitzt neben Google nur einen WhatsApp-Eintrag: kein Fall für das Zusammenführen.
        Assert.DoesNotContain(new DublettenSuche(_nummern).Suchen(stand), d => d.Personen.Any(p => p.Id == 3));
    }

    [Theory(DisplayName = "Daten werden wie bei Android gespeichert, auch ohne Jahr, unmögliche Daten abgelehnt")]
    [InlineData("24.12.1980", "1980-12-24")]
    [InlineData("1.2.2001", "2001-02-01")]
    [InlineData("24.12.", "--12-24")]
    [InlineData("29.02.", "--02-29")]
    [InlineData("31.02.2020", null)]
    [InlineData("morgen", null)]
    [Trait("Category", "Funktion:kontakte")]
    public void DatumUmwandeln(string eingabe, string? gespeichert)
    {
        Assert.Equal(gespeichert, Datum.AusAnzeige(eingabe));
        if (gespeichert is not null) Assert.Equal(gespeichert, Datum.AusAnzeige(Datum.ZurAnzeige(gespeichert)));
    }

    [Fact(DisplayName = "Adressteile, Datum und Namensteile ergeben vollständige Angaben für das Handy")]
    [Trait("Category", "Funktion:kontakte")]
    public void AngabenBearbeiten()
    {
        var adresse = Feldarten.NeueZeile(Feldarten.Adresse);
        foreach (var (spalte, wert) in new[] { ("data4", "Musterweg 1"), ("data9", "10115"), ("data7", "Berlin"), ("data10", "Deutschland") })
            Assert.True(Feldarten.Schreiben(adresse, Feldarten.Adresse.Teilfelder.Single(t => t.Spalte == spalte), wert));
        Assert.Equal("Musterweg 1\n10115 Berlin\nDeutschland", adresse.Wert("data1"));
        Assert.Equal("1", adresse.Wert("data2"));

        var geburtstag = Feldarten.NeueZeile(Feldarten.Ereignis);
        Assert.False(Feldarten.Schreiben(geburtstag, Feldarten.Ereignis.Teilfelder[0], "32.01.1990"));
        Assert.True(Feldarten.Schreiben(geburtstag, Feldarten.Ereignis.Teilfelder[0], "02.03.1990"));
        Assert.Equal("1990-03-02", geburtstag.Wert("data1"));
        Assert.Equal("Geburtstag", Feldarten.TypVon(Feldarten.Ereignis, geburtstag)?.Anzeige);

        var name = new ArbeitsDatenzeile(1, Core.Kontakte.Mimetypen.Name, new Dictionary<string, string?> { ["data2"] = "Erika", ["data3"] = "Muster", ["data7"] = "Erika" }, false);
        Felder.NamensteilSetzen(name, "data4", "Dr.");
        Assert.Equal("Dr. Erika Muster", name.Wert("data1"));
        Assert.False(name.Werte.ContainsKey("data7"));
    }

    [Fact(DisplayName = "Beim Umzug nach Google kommen Einträge in „Meine Kontakte“ und behalten gleichnamige Gruppen")]
    [Trait("Category", "Funktion:kontakte")]
    public void GruppenZiehenMit()
    {
        var stand = Stand();
        new Zusammenfuehrung(stand, _nummern).AlleUmziehen(Beispielkontakte.Google);
        var bernd = stand.Rohkontakte.Single(r => r.PersonId == 2);
        Assert.Equal(Beispielkontakte.Google, bernd.Konto);
        Assert.Equal([1L, 2L], bernd.Daten.Select(Gruppenzuordnung.GruppenId).OfType<long>().Order());
        Assert.DoesNotContain(Gruppenzuordnung.Waehlbar(stand, Beispielkontakte.Google), g => g.SystemId == Gruppenzuordnung.Favoriten);
        var angelegt = Aenderungsplan.Erstellen(stand).Pakete.SelectMany(p => p).OfType<RohkontaktAnlegen>().Single(a => a.Daten.Any(d => d.Werte.GetValueOrDefault("data1") == "Bernd Muster"));
        Assert.Equal(2, angelegt.Daten.Count(d => d.Mimetyp == Core.Kontakte.Mimetypen.Gruppe));
    }

    [Theory(DisplayName = "Mengenangaben stehen in Ein- oder Mehrzahl, nie mit Klammer")]
    [InlineData(0, "0 Änderungen")]
    [InlineData(1, "1 Änderung")]
    [InlineData(2, "2 Änderungen")]
    [Trait("Category", "Funktion:kontakte")]
    public void AnzahlImText(int anzahl, string erwartet) =>
        Assert.Equal(erwartet, Core.Anzahl.Text(anzahl, "Änderung", "Änderungen"));

    [Theory(DisplayName = "Namen werden zu vergleichbaren Schlüsseln")]
    [InlineData("Erika Mustermann", "Mustermann, Erika")]
    [InlineData("Jürgen Groß", "juergen gross")]
    [Trait("Category", "Funktion:kontakte")]
    public void NamensSchluessel(string a, string b) =>
        Assert.Equal(DublettenSuche.NamensSchluessel(a), DublettenSuche.NamensSchluessel(b));

    [Fact(DisplayName = "Eine bearbeitete Angabe wird mit allen Spalten gesetzt, geleerte Spalten ausdrücklich mit null")]
    [Trait("Category", "Funktion:kontakte")]
    public void BearbeitenErzeugtSetzen()
    {
        var stand = Stand();
        var name = stand.Rohkontakte.Single(r => r.Id == 1).Daten.Single(d => d.Mimetyp == Core.Kontakte.Mimetypen.Name);
        Felder.NameSetzen(name, "Anna-Lena", "");
        var aendern = Assert.IsType<RohkontaktAendern>(Assert.Single(Assert.Single(Aenderungsplan.Erstellen(stand).Pakete)));
        var gesetzt = Assert.Single(aendern.Setzen!);
        Assert.Equal("Anna-Lena", gesetzt.Werte["data1"]);
        Assert.True(gesetzt.Werte.ContainsKey("data3"));
        Assert.Null(gesetzt.Werte["data3"]);
        Assert.Equal(3, aendern.ErwarteteVersion);
    }

    [Fact(DisplayName = "Leere Angaben, die das Handy selbst anlegt, bleiben unberührt; nur geleerte Angaben werden entfernt")]
    [Trait("Category", "Funktion:kontakte")]
    public void LeereAngabenVomHandyBleiben()
    {
        Datenzeile Zeile(long id, string mimetyp, params (string Spalte, string? Wert)[] werte) =>
            new(id, mimetyp, werte.ToDictionary(w => w.Spalte, w => w.Wert), false);
        var g = Beispielkontakte.Google;
        var kontakt = new Rohkontakt(1, 1, g.Typ, g.Name, 4, false, true,
        [
            Zeile(10, Core.Kontakte.Mimetypen.Name, ("data1", "Erika Muster"), ("data2", "Erika"), ("data3", "Muster")),
            Zeile(11, Core.Kontakte.Mimetypen.Notiz, ("data1", null)),
            Zeile(12, Core.Kontakte.Mimetypen.Spitzname, ("data1", ""), ("data2", "1")),
            Zeile(13, Core.Kontakte.Mimetypen.Organisation, ("data2", "1")),
            Zeile(14, Core.Kontakte.Mimetypen.Notiz, ("data1", "Nachbarin")),
        ]);
        var stand = new Arbeitsstand(new KontakteAntwort("1", Beispielkontakte.Konten(), Beispielkontakte.Gruppen(), [kontakt]));
        Assert.True(Aenderungsplan.Erstellen(stand).Leer);

        stand.Rohkontakte.Single().Daten.Single(d => d.Id == 14).Werte["data1"] = "";
        var aendern = Assert.IsType<RohkontaktAendern>(Assert.Single(Assert.Single(Aenderungsplan.Erstellen(stand).Pakete)));
        Assert.Equal([14L], aendern.Entfernen);
        Assert.Null(aendern.Setzen);
    }

    [Fact(DisplayName = "Kontakte nicht beschreibbarer Konten lassen sich nicht löschen")]
    [Trait("Category", "Funktion:kontakte")]
    public void WhatsAppBleibtUnberuehrt()
    {
        var stand = Stand();
        Assert.Throws<InvalidOperationException>(() => stand.Loeschen(stand.Rohkontakte.Single(r => r.Id == 5)));
        Assert.True(Aenderungsplan.Erstellen(stand).Leer);
    }

    [Fact(DisplayName = "Ein Konflikt beendet die Übertragung; die Sicherung liegt schon vor dem ersten Paket vor")]
    [Trait("Category", "Funktion:kontakte")]
    public async Task KonfliktNachSicherung()
    {
        var stand = Stand();
        new Zusammenfuehrung(stand, _nummern).AlleUmziehen(Beispielkontakte.Google);
        var gegenstelle = new KonfliktGegenstelle(_ordner);
        var ergebnis = await Uebertragung.AusfuehrenAsync(gegenstelle, stand, Aenderungsplan.Erstellen(stand), new Sicherungen(_ordner.Daten));

        Assert.False(ergebnis.Vollstaendig);
        Assert.Equal([2L], ergebnis.Konflikte);
        Assert.True(gegenstelle.SicherungVorDemErstenPaket);
    }

    private sealed class KonfliktGegenstelle(TestOrdner ordner) : IKontaktGegenstelle
    {
        public bool SicherungVorDemErstenPaket { get; private set; }

        public string GeraeteName => "Testgerät";

        public Task<Ergebnis> AenderungenAnwendenAsync(IReadOnlyList<Aenderung> aenderungen, CancellationToken abbruch = default)
        {
            SicherungVorDemErstenPaket = Directory.EnumerateFiles(ordner.Daten.Sicherungen, "*.json").Any();
            return Task.FromResult(new Ergebnis("1", ErgebnisStatus.Konflikt, Konflikte: [2]));
        }
    }

    public void Dispose() => _ordner.Dispose();
}
