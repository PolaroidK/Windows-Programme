using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Kontaktkur.Core;
using Kontaktkur.Core.Kontakte;
using Kontaktkur.Core.Protokoll;
using Kontaktkur.Core.Sicherung;
using Kontaktkur.Core.Verbindung;

namespace Kontaktkur.ViewModels;

/// <summary>
/// Steuert das Hauptfenster: Verbindung zur App, Lesen, Arbeitsstand mit Liste und Editor, Dubletten, Umzug,
/// Sicherungen und die Übertragung des Änderungsplans.
/// </summary>
public sealed class HauptViewModel : Beobachtbar
{
    private readonly KontaktkurServer _server;
    private readonly Kopplungen _kopplungen;
    private readonly string _fingerabdruck;
    private readonly Sicherungen _sicherungen;
    private readonly Datenordner _ordner;
    private readonly Telefonnummern _nummern = new();
    private readonly List<Befehl> _befehle = [];
    private readonly HashSet<string> _ignorierteDubletten = [];
    private Sitzung? _sitzung;
    private Arbeitsstand? _stand;
    private IDisposable? _kopplungsDialog;
    private string _status = "Kein Handy verbunden.";
    private bool _beschaeftigt;
    private string _suche = "";
    private KontoAuswahl _filter = new(null, "Alle Konten");
    private PersonZeile? _auswahl;
    private KontoAuswahl? _zielkonto;
    private int _anzahlAenderungen;
    private string _planHinweis = "";
    private KontoAuswahl? _gruppenkonto;
    private KontoAuswahl _gruppenfilter = new(null, "Alle Konten");
    private string _neueGruppe = "";

    public HauptViewModel(KontaktkurServer server, Kopplungen kopplungen, string fingerabdruck, Sicherungen sicherungen, Datenordner ordner)
    {
        _server = server;
        _kopplungen = kopplungen;
        _fingerabdruck = fingerabdruck;
        _sicherungen = sicherungen;
        _ordner = ordner;
        Koppeln = Neu(KopplungStarten);
        NeuLaden = Neu(async () => await LadenAsync(true), () => Verbunden && !Beschaeftigt);
        Verwerfen = Neu(() => { if (_stand is not null) Uebernehmen(new Arbeitsstand(_stand.Ausgangsstand)); }, () => AnzahlAenderungen > 0 && !Beschaeftigt);
        Uebertragen = Neu(async () => await UebertragenAsync(), () => Verbunden && AnzahlAenderungen > 0 && !Beschaeftigt);
        AlleUmziehen = Neu(Umziehen, () => _stand is not null && Zielkonto?.Schluessel is not null && !Beschaeftigt);
        NummernVereinheitlichen = Neu(Vereinheitlichen, () => _stand is not null && !Beschaeftigt);
        DubletteZusammenfuehren = Neu(p => Zusammenfuehren((DublettenZeile)p!), () => !Beschaeftigt);
        DubletteIgnorieren = Neu(p => { _ignorierteDubletten.Add(Schluessel(((DublettenZeile)p!).Dublette)); DublettenAktualisieren(); });
        Wiederherstellen = Neu(p => SicherungWiederherstellen((SicherungsZeile)p!), () => _stand is not null && !Beschaeftigt);
        SicherungsordnerOeffnen = Neu(() => Fenster?.OrdnerOeffnen(Directory.CreateDirectory(_ordner.Sicherungen).FullName));
        GruppeAnlegen = Neu(NeueGruppeAnlegen, () => _stand is not null && Gruppenkonto?.Schluessel is not null && NeueGruppe.Trim().Length > 0 && !Beschaeftigt);
        GruppeLoeschen = Neu(p => GruppeEntfernen((GruppenZeile)p!), () => !Beschaeftigt);
        LeereGruppenLoeschen = Neu(LeereGruppenEntfernen, () => AnzahlLeereGruppen > 0 && !Beschaeftigt);

        _server.SitzungGeoeffnet += (sitzung, neu) => Ui(() => SitzungUebernehmen(sitzung, neu));
        _server.VerbindungAbgelehnt += grund => Ui(() => Status = grund);
        SicherungenAktualisieren();
    }

    public IFensterDienst? Fenster { get; set; }

    public string Titel => $"Kontaktkur {Programmversion.Text} – Die Wäsche für dein Adressbuch";

    public string Version => $"Version {Programmversion.Text}";

    public string Status { get => _status; private set => Setzen(ref _status, value); }

    public bool Verbunden => _sitzung?.Verbunden == true;

    public string VerbindungText => Verbunden ? $"Verbunden mit {_sitzung!.GeraeteName}" : "Nicht verbunden";

    public bool Beschaeftigt
    {
        get => _beschaeftigt;
        private set { if (Setzen(ref _beschaeftigt, value)) BefehlePruefen(); }
    }

    public bool HatKontakte => _stand is not null;

    public ObservableCollection<PersonZeile> Personen { get; } = [];

    public ObservableCollection<KontoAuswahl> Filter { get; } = [];

    public ObservableCollection<KontoAuswahl> Zielkonten { get; } = [];

    public ObservableCollection<RohkontaktEditor> Editoren { get; } = [];

    public ObservableCollection<DublettenZeile> Dubletten { get; } = [];

    public ObservableCollection<KontoZaehlung> KontoUebersicht { get; } = [];

    public ObservableCollection<SicherungsZeile> SicherungenListe { get; } = [];

    public ObservableCollection<GruppenZeile> Gruppenliste { get; } = [];

    /// <summary>Konto, in dem „Neue Gruppe“ anlegt; nur beschreibbare Konten.</summary>
    /// <summary>Konto, dessen Gruppen die Liste zeigt; ein beschreibbares Konto wird zugleich Konto neuer Gruppen.</summary>
    public KontoAuswahl Gruppenfilter
    {
        get => _gruppenfilter;
        set
        {
            if (value is null || !Setzen(ref _gruppenfilter, value)) return;
            if (Zielkonten.Contains(value)) Gruppenkonto = value;
            GruppenAktualisieren();
        }
    }

    public int AnzahlLeereGruppen => Gruppenliste.Count(g => g.LeerUndLoeschbar);

    public string LeereGruppenText => $"Leere Gruppen löschen ({AnzahlLeereGruppen})";

    public ICommand LeereGruppenLoeschen { get; }

    public KontoAuswahl? Gruppenkonto
    {
        get => _gruppenkonto;
        set { if (Setzen(ref _gruppenkonto, value)) BefehlePruefen(); }
    }

    public string NeueGruppe
    {
        get => _neueGruppe;
        set { if (Setzen(ref _neueGruppe, value ?? "")) BefehlePruefen(); }
    }

    public string Suche
    {
        get => _suche;
        set { if (Setzen(ref _suche, value)) ListeAktualisieren(); }
    }

    public KontoAuswahl Filterkonto
    {
        get => _filter;
        set { if (value is not null && Setzen(ref _filter, value)) ListeAktualisieren(); }
    }

    public PersonZeile? Auswahl
    {
        get => _auswahl;
        set { if (Setzen(ref _auswahl, value)) EditorenAktualisieren(); }
    }

    public KontoAuswahl? Zielkonto
    {
        get => _zielkonto;
        set { if (Setzen(ref _zielkonto, value)) BefehlePruefen(); }
    }

    public int AnzahlAenderungen
    {
        get => _anzahlAenderungen;
        private set
        {
            if (!Setzen(ref _anzahlAenderungen, value)) return;
            Melden(nameof(HatAenderungen));
            BefehlePruefen();
        }
    }

    public bool HatAenderungen => AnzahlAenderungen > 0;

    public string PlanHinweis { get => _planHinweis; private set => Setzen(ref _planHinweis, value); }

    public string DublettenTitel => Dubletten.Count == 0 ? "Dubletten" : $"Dubletten ({Dubletten.Count})";

    public string DublettenHinweis => Dubletten.Count == 0 ? "Keine vermuteten Dubletten." : $"{Anzahl.Text(Dubletten.Count, "vermutete Dublette", "vermutete Dubletten")}.";

    public ICommand Koppeln { get; }
    public ICommand NeuLaden { get; }
    public ICommand Verwerfen { get; }
    public ICommand Uebertragen { get; }
    public ICommand AlleUmziehen { get; }
    public ICommand NummernVereinheitlichen { get; }
    public ICommand DubletteZusammenfuehren { get; }
    public ICommand DubletteIgnorieren { get; }
    public ICommand Wiederherstellen { get; }
    public ICommand SicherungsordnerOeffnen { get; }
    public ICommand GruppeAnlegen { get; }
    public ICommand GruppeLoeschen { get; }

    private Befehl Neu(Action aktion, Func<bool>? erlaubt = null) => Neu(_ => aktion(), erlaubt);

    private Befehl Neu(Action<object?> aktion, Func<bool>? erlaubt = null)
    {
        var befehl = new Befehl(aktion, erlaubt);
        _befehle.Add(befehl);
        return befehl;
    }

    private Befehl Neu(Func<Task> aktion, Func<bool>? erlaubt = null) => Neu(() => { _ = aktion(); }, erlaubt);

    private void BefehlePruefen()
    {
        foreach (var befehl in _befehle) befehl.Pruefen();
    }

    private static void Ui(Action aktion)
    {
        if (Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess()) dispatcher.BeginInvoke(aktion);
        else aktion();
    }

    private void KopplungStarten()
    {
        var adressen = KopplungsLink.LokaleAdressen();
        if (adressen.Count == 0)
        {
            Fenster?.Meldung("Kein WLAN gefunden.");
            return;
        }
        var link = KopplungsLink.Erzeugen(adressen, _server.Port, _fingerabdruck, _kopplungen.CodeErzeugen(), Environment.MachineName);
        _kopplungsDialog = Fenster?.KopplungZeigen(link, adressen, () =>
        {
            _kopplungen.CodeVerwerfen();
            _kopplungsDialog = null;
        });
    }

    private void SitzungUebernehmen(Sitzung sitzung, bool neu)
    {
        _kopplungsDialog?.Dispose();
        _sitzung = sitzung;
        sitzung.Getrennt += (s, grund) => Ui(() =>
        {
            if (_sitzung != s) return;
            Status = grund;
            Melden(nameof(Verbunden));
            Melden(nameof(VerbindungText));
            BefehlePruefen();
        });
        Status = neu ? $"{sitzung.GeraeteName} ist gekoppelt." : $"{sitzung.GeraeteName} ist verbunden.";
        Melden(nameof(Verbunden));
        Melden(nameof(VerbindungText));
        BefehlePruefen();
        if (AnzahlAenderungen == 0) _ = LadenAsync(false);
    }

    private async Task LadenAsync(bool nachfragen)
    {
        if (_sitzung is null) return;
        if (nachfragen && AnzahlAenderungen > 0 && Fenster?.Frage("Neu laden verwirft die noch nicht übertragenen Änderungen. Fortfahren?") != true) return;
        Beschaeftigt = true;
        Status = "Kontakte werden gelesen …";
        try
        {
            var antwort = await _sitzung.KontakteLesenAsync();
            Uebernehmen(new Arbeitsstand(antwort));
            Status = $"{_sitzung.GeraeteName}: {Anzahl.Text(antwort.Rohkontakte.Count, "Eintrag", "Einträge")} in {Anzahl.Text(antwort.Konten.Count, "Konto", "Konten")} gelesen.";
        }
        catch (Exception fehler) when (fehler is IOException or TimeoutException or AppFehlerException or Core.Protokoll.UngueltigeNachrichtException)
        {
            Status = $"Lesen fehlgeschlagen: {fehler.Message}";
        }
        finally
        {
            Beschaeftigt = false;
        }
    }

    private void Uebernehmen(Arbeitsstand stand)
    {
        _stand = stand;
        Filter.Clear();
        Filter.Add(new KontoAuswahl(null, "Alle Konten"));
        Zielkonten.Clear();
        foreach (var konto in stand.Konten)
        {
            var auswahl = new KontoAuswahl(new KontoSchluessel(konto.KontoTyp, konto.KontoName), KontoText(konto));
            Filter.Add(auswahl);
            if (konto.Beschreibbar) Zielkonten.Add(auswahl);
        }
        _filter = Filter[0];
        Melden(nameof(Filterkonto));
        Zielkonto = Zielkonten.FirstOrDefault(k => k.Schluessel?.Typ == "com.google") ?? Zielkonten.FirstOrDefault();
        Gruppenkonto = Zielkonto;
        // Die Gruppen erscheinen zuerst für das Zielkonto; gleichnamige Gruppen anderer Konten zeigt „Alle Konten“.
        _gruppenfilter = Zielkonto ?? Filter[0];
        Melden(nameof(Gruppenfilter));
        Melden(nameof(HatKontakte));
        Aktualisieren();
    }

    /// <summary>Nach jeder Änderung am Arbeitsstand: Liste, Editor, Dubletten, Übersicht und Planumfang neu bilden.</summary>
    private void Aktualisieren()
    {
        ListeAktualisieren();
        DublettenAktualisieren();
        UebersichtAktualisieren();
        GruppenAktualisieren();
        PlanAktualisieren();
    }

    private void GruppenAktualisieren()
    {
        Gruppenliste.Clear();
        if (_stand is null) return;
        var stand = _stand;
        var filter = Gruppenfilter.Schluessel;
        foreach (var gruppe in stand.Gruppen.Where(g => !Gruppenzuordnung.IstFavoritengruppe(g))
                     .Where(g => filter is null || new KontoSchluessel(g.KontoTyp, g.KontoName) == filter)
                     .OrderBy(g => KontoText(new KontoSchluessel(g.KontoTyp, g.KontoName)), StringComparer.CurrentCultureIgnoreCase)
                     .ThenBy(g => g.SystemId is null).ThenBy(Gruppenzuordnung.Anzeigename, StringComparer.CurrentCultureIgnoreCase))
        {
            var konto = new KontoSchluessel(gruppe.KontoTyp, gruppe.KontoName);
            var beschreibbar = stand.IstBeschreibbar(konto);
            var system = Gruppenzuordnung.IstSystemgruppe(gruppe);
            var hinweis = !beschreibbar ? "Nur lesen" : system ? "Vorgegeben" : gruppe.Id < 0 ? "Neu" : "";
            var mitglieder = stand.Rohkontakte.Count(r => Gruppenzuordnung.IstMitglied(r, gruppe));
            Gruppenliste.Add(new GruppenZeile(gruppe, KontoText(konto), mitglieder, beschreibbar && !system, hinweis, GruppeUmbenennen, GruppeLoeschen));
        }
        Melden(nameof(AnzahlLeereGruppen));
        Melden(nameof(LeereGruppenText));
        BefehlePruefen();
    }

    private void LeereGruppenEntfernen()
    {
        if (_stand is null) return;
        var leer = Gruppenliste.Where(g => g.LeerUndLoeschbar).ToList();
        if (leer.Count == 0) return;
        var namen = string.Join(", ", leer.Select(g => $"„{g.Name}“"));
        if (Fenster?.Frage($"{Anzahl.Text(leer.Count, "leere Gruppe", "leere Gruppen")} löschen: {namen}? Gelöscht wird erst beim Übertragen.") != true) return;
        foreach (var zeile in leer) _stand.GruppeLoeschen(zeile.Gruppe);
        Aktualisieren();
        Status = $"{Anzahl.Text(leer.Count, "leere Gruppe", "leere Gruppen")} zum Löschen vorgemerkt.";
    }

    private void NeueGruppeAnlegen()
    {
        if (_stand is null || Gruppenkonto?.Schluessel is not { } konto) return;
        try
        {
            var gruppe = _stand.GruppeAnlegen(konto, NeueGruppe);
            NeueGruppe = "";
            // Die neue Gruppe soll sichtbar sein, auch wenn die Liste gerade ein anderes Konto zeigt.
            if (Gruppenfilter.Schluessel is { } gefiltert && gefiltert != konto) _gruppenfilter = Filter.FirstOrDefault(f => f.Schluessel == konto) ?? Filter[0];
            Melden(nameof(Gruppenfilter));
            Aktualisieren();
            Status = $"Gruppe „{gruppe.Titel}“ vorgemerkt.";
        }
        catch (InvalidOperationException fehler)
        {
            Fenster?.Meldung(fehler.Message);
        }
    }

    /// <summary>Umbenennen aus der Liste: ändert nur die Zeile, damit das Eingabefeld seinen Fokus behält.</summary>
    private bool GruppeUmbenennen(GruppenZeile zeile, string titel)
    {
        if (_stand is null) return false;
        try
        {
            zeile.Ersetzen(_stand.GruppeUmbenennen(zeile.Gruppe, titel));
            EditorenAktualisieren();
            PlanAktualisieren();
            return true;
        }
        catch (InvalidOperationException fehler)
        {
            Fenster?.Meldung(fehler.Message);
            return false;
        }
    }

    private void GruppeEntfernen(GruppenZeile zeile)
    {
        if (_stand is null) return;
        if (Fenster?.Frage($"Gruppe „{zeile.Name}“ löschen? Die Kontakte bleiben erhalten. Gelöscht wird erst beim Übertragen.") != true) return;
        try
        {
            _stand.GruppeLoeschen(zeile.Gruppe);
            Aktualisieren();
        }
        catch (InvalidOperationException fehler)
        {
            Fenster?.Meldung(fehler.Message);
        }
    }

    private void PlanAktualisieren()
    {
        if (_stand is null) return;
        try
        {
            var plan = Aenderungsplan.Erstellen(_stand);
            AnzahlAenderungen = plan.Anzahl;
            PlanHinweis = plan.Leer ? "Keine Änderungen vorgemerkt." : $"{Anzahl.Text(plan.Anzahl, "Änderung", "Änderungen")} vorgemerkt.";
        }
        catch (InvalidOperationException fehler)
        {
            AnzahlAenderungen = 0;
            PlanHinweis = fehler.Message;
        }
    }

    private void ListeAktualisieren()
    {
        if (_stand is null) return;
        var gewaehlt = Auswahl?.Id;
        var suche = Suche.Trim();
        Personen.Clear();
        foreach (var person in _stand.Personen())
        {
            if (Filterkonto.Schluessel is { } konto && !person.Konten.Contains(konto)) continue;
            var zeile = new PersonZeile(person, KontoText, KontoKurz, _nummern);
            if (suche.Length > 0 && !zeile.Suchtext.Contains(suche, StringComparison.CurrentCultureIgnoreCase)) continue;
            Personen.Add(zeile);
        }
        _auswahl = Personen.FirstOrDefault(p => p.Id == gewaehlt);
        Melden(nameof(Auswahl));
        EditorenAktualisieren();
    }

    private void EditorenAktualisieren()
    {
        Editoren.Clear();
        if (_stand is null || Auswahl is null) return;
        foreach (var roh in Auswahl.Person.Rohkontakte.OrderBy(r => _stand.IstBeschreibbar(r) ? 0 : 1))
            Editoren.Add(new RohkontaktEditor(roh, KontoText(roh.Konto), _stand.IstBeschreibbar(roh), Gruppenzuordnung.Waehlbar(_stand, roh.Konto),
                Bearbeitet, RohkontaktLoeschen, titel => GruppeImEditorAnlegen(roh.Konto, titel)));
    }

    /// <summary>Neue Gruppe aus dem Editor heraus; die Editoren bleiben stehen, damit der Fokus nicht springt.</summary>
    private Gruppe? GruppeImEditorAnlegen(KontoSchluessel konto, string titel)
    {
        if (_stand is null) return null;
        try
        {
            var gruppe = _stand.GruppeAnlegen(konto, titel);
            GruppenAktualisieren();
            PlanAktualisieren();
            Status = $"Gruppe „{gruppe.Titel}“ vorgemerkt.";
            return gruppe;
        }
        catch (InvalidOperationException fehler)
        {
            Fenster?.Meldung(fehler.Message);
            return null;
        }
    }

    /// <summary>Bearbeitungen im Editor ändern nur Werte; die Liste wird beim Verlassen nicht neu aufgebaut, um den Fokus zu halten.</summary>
    private void Bearbeitet() => PlanAktualisieren();

    private void RohkontaktLoeschen(ArbeitsRohkontakt roh)
    {
        if (_stand is null) return;
        if (Fenster?.Frage($"Diesen Eintrag im Konto {KontoText(roh.Konto)} löschen? Gelöscht wird erst beim Übertragen.") != true) return;
        _stand.Loeschen(roh);
        Aktualisieren();
    }

    private void DublettenAktualisieren()
    {
        Dubletten.Clear();
        if (_stand is not null)
        {
            foreach (var dublette in new DublettenSuche(_nummern).Suchen(_stand).Where(d => !_ignorierteDubletten.Contains(Schluessel(d))))
                Dubletten.Add(new DublettenZeile(dublette, Zielkonten, DubletteZusammenfuehren, KontoText, _nummern) { Ziel = Zielkonto ?? Zielkonten.FirstOrDefault() });
        }
        Melden(nameof(DublettenHinweis));
        Melden(nameof(DublettenTitel));
    }

    private static string Schluessel(Dublette dublette) => string.Join(',', dublette.Personen.Select(p => p.Id).Order());

    private void UebersichtAktualisieren()
    {
        KontoUebersicht.Clear();
        if (_stand is null) return;
        foreach (var konto in _stand.Konten)
        {
            var schluessel = new KontoSchluessel(konto.KontoTyp, konto.KontoName);
            KontoUebersicht.Add(new KontoZaehlung(KontoText(konto), _stand.Rohkontakte.Count(r => r.Konto == schluessel), konto.Beschreibbar));
        }
    }

    private void Zusammenfuehren(DublettenZeile zeile)
    {
        if (_stand is null || zeile.Ziel?.Schluessel is not { } ziel) return;
        new Zusammenfuehrung(_stand, _nummern).Zusammenfuehren([.. zeile.Dublette.Personen.Select(p => p.Id)], ziel);
        Aktualisieren();
    }

    private void Umziehen()
    {
        if (_stand is null || Zielkonto?.Schluessel is not { } ziel) return;
        var anzahl = new Zusammenfuehrung(_stand, _nummern).AlleUmziehen(ziel);
        Aktualisieren();
        Status = anzahl == 0 ? "Alles liegt schon im Zielkonto." : $"{Anzahl.Text(anzahl, "Person", "Personen")} zum Umzug vorgemerkt.";
    }

    private void Vereinheitlichen()
    {
        if (_stand is null) return;
        var anzahl = 0;
        foreach (var roh in _stand.Rohkontakte.Where(_stand.IstBeschreibbar))
        {
            foreach (var zeile in roh.Daten.Where(d => d.Mimetyp == Mimetypen.Telefon && d.Wert("data1") is { Length: > 0 }))
            {
                var international = _nummern.International(zeile.Wert("data1")!);
                if (international == zeile.Wert("data1")) continue;
                zeile.Werte["data1"] = international;
                zeile.Werte.Remove("data4");
                anzahl++;
            }
        }
        Aktualisieren();
        Status = anzahl == 0 ? "Alle Nummern sind schon einheitlich." : $"{Anzahl.Text(anzahl, "Nummer", "Nummern")} vereinheitlicht.";
    }

    private void SicherungWiederherstellen(SicherungsZeile zeile)
    {
        if (_stand is null) return;
        Sicherungsstand sicherung;
        try
        {
            sicherung = Sicherungen.Laden(zeile.Datei.Pfad);
        }
        catch (Exception fehler) when (fehler is IOException or System.Text.Json.JsonException)
        {
            Fenster?.Meldung($"Die Sicherung lässt sich nicht lesen: {fehler.Message}");
            return;
        }
        var ergebnis = Wiederherstellung.Vorbereiten(_stand, sicherung, Zielkonto?.Schluessel);
        Aktualisieren();
        Fenster?.Meldung(ergebnis.Wiederhergestellt == 0 && ergebnis.OhneZielkonto == 0
            ? "Alle Kontakte dieser Sicherung sind auf dem Handy vorhanden."
            : $"{Anzahl.Text(ergebnis.Wiederhergestellt, "fehlender Kontakt", "fehlende Kontakte")} zum Wiederherstellen vorgemerkt." +
              (ergebnis.OhneZielkonto > 0 ? $" {ergebnis.OhneZielkonto} ohne Zielkonto." : ""));
    }

    private async Task UebertragenAsync()
    {
        if (_stand is null || _sitzung is null) return;
        Aenderungsplan plan;
        try
        {
            plan = Aenderungsplan.Erstellen(_stand);
        }
        catch (InvalidOperationException fehler)
        {
            Fenster?.Meldung(fehler.Message);
            return;
        }
        if (plan.Leer || Fenster?.PlanBestaetigen(plan) != true) return;
        Beschaeftigt = true;
        Status = "Sicherung wird angelegt …";
        try
        {
            var fortschritt = new Progress<(int Fertig, int Gesamt)>(f => Status = $"Übertragen: Paket {f.Fertig} von {f.Gesamt} …");
            var ergebnis = await Uebertragung.AusfuehrenAsync(_sitzung, _stand, plan, _sicherungen, fortschritt);
            SicherungenAktualisieren();
            Fenster?.Meldung(ergebnis.Vollstaendig
                ? $"Fertig: {Anzahl.Text(plan.Anzahl, "Änderung", "Änderungen")} übertragen. Sicherung vom Stand davor: {Path.GetFileName(ergebnis.Sicherung.Pfad)}."
                : ergebnis.GruppenKonflikte is { Count: > 0 } gruppen
                    ? $"{ergebnis.AngewendetePakete} von {Anzahl.Text(ergebnis.Pakete, "Paket", "Paketen")} übertragen. {Anzahl.Text(gruppen.Count, "Gruppe gibt", "Gruppen gibt")} es auf dem Handy nicht mehr. Kontakte neu geladen."
                    : $"{ergebnis.AngewendetePakete} von {Anzahl.Text(ergebnis.Pakete, "Paket", "Paketen")} übertragen. {Anzahl.Text(ergebnis.Konflikte.Count, "Kontakt wurde", "Kontakte wurden")} inzwischen auf dem Handy geändert. Kontakte neu geladen.");
        }
        catch (Exception fehler) when (fehler is IOException or TimeoutException or AppFehlerException or Core.Protokoll.UngueltigeNachrichtException or UnauthorizedAccessException)
        {
            Fenster?.Meldung($"Übertragung abgebrochen: {fehler.Message}");
        }
        finally
        {
            Beschaeftigt = false;
        }
        AnzahlAenderungen = 0;
        await LadenAsync(false);
    }

    private void SicherungenAktualisieren()
    {
        SicherungenListe.Clear();
        foreach (var datei in _sicherungen.Auflisten()) SicherungenListe.Add(new SicherungsZeile(datei));
    }

    private string KontoText(KontoSchluessel schluessel) =>
        _stand is null ? schluessel.Typ : Kontobeschriftung.Text(_stand, schluessel);

    private string KontoKurz(KontoSchluessel schluessel) =>
        _stand is null ? schluessel.Typ : Kontobeschriftung.Kurz(_stand, schluessel);

    private static string KontoText(Core.Protokoll.Konto konto) => Kontobeschriftung.Text(konto);
}
