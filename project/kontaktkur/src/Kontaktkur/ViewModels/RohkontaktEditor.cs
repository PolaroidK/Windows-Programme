using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using Kontaktkur.Core.Kontakte;
using Kontaktkur.Core.Protokoll;

namespace Kontaktkur.ViewModels;

/// <summary>Eine Spalte einer Angabe im Editor, etwa „PLZ“; meldet unmögliche Eingaben wie den 31.02.</summary>
public sealed class TeilfeldEditor(ArbeitsDatenzeile zeile, Teilfeld feld, bool bearbeitbar, Action geaendert) : Beobachtbar, INotifyDataErrorInfo
{
    private string? _ungueltigeEingabe;

    public string Beschriftung => feld.Beschriftung;

    public bool HatBeschriftung => feld.Beschriftung.Length > 0;

    public bool Mehrzeilig => feld.Format == Teilfeldformat.Mehrzeilig;

    public string Platzhalter => feld.Format == Teilfeldformat.Datum ? "TT.MM.JJJJ oder TT.MM." : feld.Beschriftung;

    public bool Bearbeitbar { get; } = bearbeitbar;

    public string Wert
    {
        get => _ungueltigeEingabe ?? Feldarten.Lesen(zeile, feld);
        set
        {
            if (!Bearbeitbar || value == Wert) return;
            var gueltig = Feldarten.Schreiben(zeile, feld, value);
            _ungueltigeEingabe = gueltig ? null : value;
            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(nameof(Wert)));
            Melden();
            if (gueltig) geaendert();
        }
    }

    public bool HasErrors => _ungueltigeEingabe is not null;

    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    public IEnumerable GetErrors(string? propertyName) =>
        HasErrors && propertyName == nameof(Wert) ? new[] { "Bitte ein Datum wie 24.12.1980 oder 24.12. eingeben." } : Array.Empty<string>();
}

/// <summary>Eine Angabe wie Telefon oder Adresse: Art, Typ und Teilfelder. Unbekannte Arten anderer Apps bleiben schreibgeschützt.</summary>
public sealed class FeldEditor : Beobachtbar
{
    private readonly Action _geaendert;

    public FeldEditor(ArbeitsDatenzeile zeile, bool beschreibbar, Action geaendert)
    {
        Zeile = zeile;
        _geaendert = geaendert;
        Art = Feldarten.Zu(zeile.Mimetyp);
        Bearbeitbar = beschreibbar && Art is not null;
        Entfernbar = beschreibbar;
        Teilfelder = Art is null
            ? [new TeilfeldEditor(zeile, new Teilfeld("data1", ""), false, geaendert)]
            : [.. Art.Teilfelder.Select(t => new TeilfeldEditor(zeile, t, Bearbeitbar, geaendert))];
        Typen = Art is null ? [] : Feldarten.TypenFuer(Art, zeile);
    }

    public ArbeitsDatenzeile Zeile { get; }

    public Feldart? Art { get; }

    public string Bezeichnung => Art?.Anzeige ?? Mimetypen.Anzeigename(Zeile.Mimetyp);

    /// <summary>Linien-Symbol aus Segoe Fluent Icons.</summary>
    public string Symbol => Zeile.Mimetyp switch
    {
        Mimetypen.Telefon => "\uE717",
        Mimetypen.Email => "\uE715",
        Mimetypen.Adresse => "\uE80F",
        Mimetypen.Ereignis => "\uE787",
        Mimetypen.Organisation => "\uE821",
        Mimetypen.Webseite => "\uE774",
        Mimetypen.Beziehung => "\uE716",
        Mimetypen.Notiz => "\uE70B",
        Mimetypen.Spitzname => "\uE77B",
        _ => "\uE946",
    };

    public bool Bearbeitbar { get; }

    public bool Entfernbar { get; }

    public IReadOnlyList<TeilfeldEditor> Teilfelder { get; }

    public IReadOnlyList<Angabentyp> Typen { get; }

    public bool HatTypen => Typen.Count > 0;

    public Angabentyp? Typ
    {
        get => Art is null ? null : Typen.FirstOrDefault(t => t.Wert == Feldarten.TypVon(Art, Zeile)?.Wert);
        set
        {
            if (!Bearbeitbar || value is null || value == Typ) return;
            Feldarten.TypSetzen(Zeile, value);
            Melden();
            _geaendert();
        }
    }
}

/// <summary>Gruppe zum An- und Abwählen im Editor.</summary>
public sealed class GruppenAuswahl(ArbeitsRohkontakt roh, Gruppe gruppe, bool bearbeitbar, Action geaendert) : Beobachtbar
{
    public string Name => Gruppenzuordnung.Anzeigename(gruppe);

    public bool Bearbeitbar { get; } = bearbeitbar;

    public bool Mitglied
    {
        get => Gruppenzuordnung.IstMitglied(roh, gruppe);
        set
        {
            if (!Bearbeitbar || value == Mitglied) return;
            Gruppenzuordnung.Setzen(roh, gruppe, value);
            Melden();
            geaendert();
        }
    }
}

/// <summary>Ein Namensteil wie „Titel“ oder „Zweiter Vorname“.</summary>
/// <remarks><paramref name="namenszeile"/> liefert die Namenszeile; mit true legt sie eine fehlende an.</remarks>
public sealed class NamensteilEditor(Func<bool, ArbeitsDatenzeile?> namenszeile, Teilfeld feld, bool bearbeitbar, Action geaendert) : Beobachtbar
{
    public string Spalte => feld.Spalte;

    public string Beschriftung => feld.Beschriftung;

    public bool Bearbeitbar { get; } = bearbeitbar;

    public string Wert
    {
        get => namenszeile(false)?.Wert(feld.Spalte) ?? "";
        set
        {
            if (!Bearbeitbar || value.Trim() == Wert) return;
            Felder.NamensteilSetzen(namenszeile(true)!, feld.Spalte, value);
            Melden();
            geaendert();
        }
    }
}

/// <summary>
/// Editor eines Rohkontakts, gegliedert wie in der Kontakte-App: Name, Angaben, Gruppen, Favorit. Änderungen wirken
/// nur auf den Arbeitsstand; aufs Handy gehen sie erst mit „Prüfen und übertragen“.
/// </summary>
public sealed class RohkontaktEditor : Beobachtbar
{
    private const string VornameSpalte = "data2";
    private const string NachnameSpalte = "data3";
    private readonly ArbeitsRohkontakt _roh;
    private readonly Action _geaendert;
    private readonly Func<string, Gruppe?>? _gruppeAnlegen;
    private bool _weitereNamensteile;
    private string _neueGruppe = "";

    /// <remarks>
    /// <paramref name="gruppeAnlegen"/> merkt eine neue Gruppe im Konto dieses Eintrags vor; null, wenn das nicht gelang
    /// (die Meldung zeigt der Aufrufer).
    /// </remarks>
    public RohkontaktEditor(ArbeitsRohkontakt roh, string kontoText, bool beschreibbar, IEnumerable<Gruppe> gruppen, Action geaendert,
        Action<ArbeitsRohkontakt> loeschen, Func<string, Gruppe?>? gruppeAnlegen = null)
    {
        _roh = roh;
        _geaendert = geaendert;
        _gruppeAnlegen = beschreibbar ? gruppeAnlegen : null;
        KontoText = kontoText;
        Beschreibbar = beschreibbar;
        Namensteile = [.. Felder.Namensteile.Select(t => new NamensteilEditor(Namenszeile, t, beschreibbar, geaendert))];
        Vorname = Namensteile.Single(n => n.Spalte == VornameSpalte);
        Nachname = Namensteile.Single(n => n.Spalte == NachnameSpalte);
        WeitereNamensteilListe = [.. Namensteile.Where(n => n != Vorname && n != Nachname)];
        _weitereNamensteile = WeitereNamensteilListe.Any(n => n.Wert.Length > 0);
        var reihenfolge = Feldarten.Alle.Select(a => a.Mimetyp).ToList();
        Angaben = [.. roh.Daten.Where(d => d.Mimetyp is not (Mimetypen.Name or Mimetypen.Gruppe or Mimetypen.Foto))
            .OrderBy(d => reihenfolge.IndexOf(d.Mimetyp) is var i and >= 0 ? i : int.MaxValue)
            .Select(NeuerFeldEditor)];
        Gruppen = [.. gruppen.Select(g => new GruppenAuswahl(roh, g, beschreibbar, geaendert))];
        AngabeEntfernen = new Befehl(p => Entfernen((FeldEditor)p!), () => Beschreibbar);
        Loeschen = new Befehl(() => loeschen(_roh), () => Beschreibbar);
        GruppeAnlegen = new Befehl(NeueGruppeAnlegen, () => _gruppeAnlegen is not null);
        AngabeHinzufuegen = new Befehl(p => Hinzufuegen((Feldart)p!), () => Beschreibbar);
    }

    public string KontoText { get; }

    public bool Beschreibbar { get; }

    public string Status => _roh.IstNeu ? "Neu" : Beschreibbar ? "" : "Nur lesen";

    public bool HatStatus => Status.Length > 0;

    public IReadOnlyList<NamensteilEditor> Namensteile { get; }

    public NamensteilEditor Vorname { get; }

    public NamensteilEditor Nachname { get; }

    public IReadOnlyList<NamensteilEditor> WeitereNamensteilListe { get; }

    public bool WeitereNamensteile { get => _weitereNamensteile; set => Setzen(ref _weitereNamensteile, value); }

    public ObservableCollection<FeldEditor> Angaben { get; }

    public ObservableCollection<GruppenAuswahl> Gruppen { get; }

    /// <summary>Der Gruppenbereich erscheint, wenn es Gruppen gibt oder sich hier eine anlegen lässt.</summary>
    public bool HatGruppen => Gruppen.Count > 0 || KannGruppenAnlegen;

    public bool KannGruppenAnlegen => _gruppeAnlegen is not null;

    public string NeueGruppe { get => _neueGruppe; set => Setzen(ref _neueGruppe, value); }

    public ICommand GruppeAnlegen { get; }

    /// <summary>Angaben, die sich hinzufügen lassen; die Auswahl legt sofort eine leere Angabe an.</summary>
    public IReadOnlyList<Feldart> Hinzufuegbar => Beschreibbar ? Feldarten.Alle : [];

    /// <summary>Legt eine leere Angabe der gewählten Art an; erst ein eingetragener Wert erzeugt eine Änderung.</summary>
    public ICommand AngabeHinzufuegen { get; }

    public bool Favorit
    {
        get => _roh.Favorit;
        set
        {
            if (!Beschreibbar || value == _roh.Favorit) return;
            _roh.Favorit = value;
            Melden();
            _geaendert();
        }
    }

    public ICommand AngabeEntfernen { get; }

    public ICommand Loeschen { get; }

    private ArbeitsDatenzeile? Namenszeile(bool anlegen)
    {
        var zeile = _roh.Daten.FirstOrDefault(d => d.Mimetyp == Mimetypen.Name);
        if (zeile is null && anlegen)
        {
            zeile = new ArbeitsDatenzeile(0, Mimetypen.Name, new Dictionary<string, string?>(), false);
            _roh.Daten.Add(zeile);
        }
        return zeile;
    }

    private void Hinzufuegen(Feldart art)
    {
        var zeile = Feldarten.NeueZeile(art);
        _roh.Daten.Add(zeile);
        Angaben.Add(NeuerFeldEditor(zeile));
    }

    private void NeueGruppeAnlegen()
    {
        if (_gruppeAnlegen?.Invoke(NeueGruppe) is not { } gruppe) return;
        var auswahl = new GruppenAuswahl(_roh, gruppe, Beschreibbar, _geaendert);
        Gruppen.Add(auswahl);
        auswahl.Mitglied = true;
        NeueGruppe = "";
    }

    private FeldEditor NeuerFeldEditor(ArbeitsDatenzeile zeile) => new(zeile, Beschreibbar, _geaendert);

    private void Entfernen(FeldEditor feld)
    {
        _roh.Daten.Remove(feld.Zeile);
        Angaben.Remove(feld);
        _geaendert();
    }
}
