using Kontaktkur.Core.Protokoll;

namespace Kontaktkur.Core.Kontakte;

/// <summary>Ein Eintrag der Vorschau: welche Person, in welchem Konto, was passiert.</summary>
public sealed record Planeintrag(string Person, string Konto, string Beschreibung);

/// <summary>
/// Vergleicht Ausgangs- und Arbeitsstand und bildet daraus die Änderungen für die App, gebündelt in Pakete mit
/// höchstens 100 Änderungen. Änderungen einer Person bleiben im selben Paket, damit Anlegen im Zielkonto und Löschen
/// der Kopien gemeinsam gelingen oder gemeinsam unterbleiben. Neue und umbenannte Gruppen kommen in die ersten Pakete,
/// damit Mitgliedschaften danach ihre echte Kennung tragen; gelöschte Gruppen in die letzten.
/// </summary>
public sealed class Aenderungsplan
{
    public const int HoechstePaketgroesse = 100;

    /// <summary>
    /// Höchstes Gewicht eines Pakets nach dem Vertrag: Änderungen plus alle übertragenen Datenzeilen. So bleibt die App
    /// unter der Grenze des Android-Kontaktspeichers für einen Batch ohne Zwischenstände (500 Operationen).
    /// </summary>
    public const int HoechstesPaketgewicht = 250;

    private Aenderungsplan(IReadOnlyList<IReadOnlyList<Aenderung>> pakete, IReadOnlyList<Planeintrag> eintraege)
    {
        Pakete = pakete;
        Eintraege = eintraege;
    }

    public IReadOnlyList<IReadOnlyList<Aenderung>> Pakete { get; }

    public IReadOnlyList<Planeintrag> Eintraege { get; }

    public int Anzahl => Pakete.Sum(p => p.Count);

    public bool Leer => Anzahl == 0;

    public static Aenderungsplan Erstellen(Arbeitsstand stand)
    {
        var vorher = stand.Ausgangsstand.Rohkontakte.ToDictionary(r => r.Id);
        var nachher = stand.Rohkontakte.Where(r => !r.IstNeu).ToDictionary(r => r.Id);
        long PersonVon(Rohkontakt alt) =>
            nachher.TryGetValue(alt.Id, out var jetzt) ? jetzt.PersonId : stand.PersonDerEntfernten.GetValueOrDefault(alt.Id, alt.KontaktId);
        var namen = stand.Personen().ToDictionary(p => p.Id, p => p.Anzeigename);
        string Name(long personId, Rohkontakt? alt = null) =>
            namen.GetValueOrDefault(personId)
            ?? alt?.Daten.Where(d => d.Mimetyp == Mimetypen.Name).Select(d => d.Werte.GetValueOrDefault("data1")).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
            ?? "(ohne Namen)";
        string KontoText(string typ, string name) => Kontobeschriftung.Text(stand, new KontoSchluessel(typ, name));

        var jePerson = new SortedDictionary<long, List<Aenderung>>();
        var eintraege = new List<Planeintrag>();
        void Hinzu(long person, Aenderung aenderung, Planeintrag eintrag)
        {
            if (!jePerson.TryGetValue(person, out var liste)) jePerson[person] = liste = [];
            liste.Add(aenderung);
            eintraege.Add(eintrag);
        }

        foreach (var neu in stand.Rohkontakte.Where(r => r.IstNeu))
        {
            var daten = neu.Daten.Where(d => HatInhalt(d.Mimetyp, d.Werte))
                .Select(d => new NeueDatenzeile(d.Mimetyp, Bereinigt(d.Werte), d.Primaer)).ToList();
            // Nur Gruppenmitgliedschaften ohne eigene Angaben ergeben keinen Kontakt.
            if (daten.All(d => d.Mimetyp == Mimetypen.Gruppe)) continue;
            Hinzu(neu.PersonId,
                new RohkontaktAnlegen($"n{-neu.Id}", neu.KontoTyp, neu.KontoName, daten, neu.Favorit, neu.FotoVon),
                new Planeintrag(Name(neu.PersonId), KontoText(neu.KontoTyp, neu.KontoName), $"anlegen mit {Beschreiben(daten.Select(d => d.Mimetyp))}"));
        }

        foreach (var (id, alt) in vorher)
        {
            var personId = PersonVon(alt);
            if (!nachher.TryGetValue(id, out var jetzt))
            {
                Pruefen(stand, alt.KontoTyp, alt.KontoName);
                Hinzu(personId, new RohkontaktLoeschen(id, alt.Version),
                    new Planeintrag(Name(personId, alt), KontoText(alt.KontoTyp, alt.KontoName), "löschen"));
                continue;
            }
            if (VergleicheAenderung(alt, jetzt) is not { } aenderung) continue;
            Pruefen(stand, alt.KontoTyp, alt.KontoName);
            Hinzu(personId, aenderung, new Planeintrag(Name(personId), KontoText(alt.KontoTyp, alt.KontoName), BeschreibeAenderung(aenderung)));
        }

        var gruppenVorher = stand.Ausgangsstand.Gruppen.ToDictionary(g => g.Id);
        var gruppenNachher = stand.Gruppen.Where(g => g.Id > 0).ToDictionary(g => g.Id);
        var gruppenVorab = new List<Aenderung>();
        var gruppenZuletzt = new List<Aenderung>();
        string GruppenName(Gruppe g) => $"Gruppe „{Gruppenzuordnung.Anzeigename(g)}“";
        foreach (var neu in stand.Gruppen.Where(g => g.Id < 0))
        {
            Pruefen(stand, neu.KontoTyp, neu.KontoName);
            gruppenVorab.Add(new GruppeAnlegen(GruppenRef(neu.Id), neu.KontoTyp, neu.KontoName, neu.Titel));
            eintraege.Add(new Planeintrag(GruppenName(neu), KontoText(neu.KontoTyp, neu.KontoName), "anlegen"));
        }
        foreach (var (id, alt) in gruppenVorher)
        {
            if (!gruppenNachher.TryGetValue(id, out var jetzt))
            {
                Pruefen(stand, alt.KontoTyp, alt.KontoName);
                gruppenZuletzt.Add(new GruppeLoeschen(id));
                eintraege.Add(new Planeintrag(GruppenName(alt), KontoText(alt.KontoTyp, alt.KontoName), "löschen; die Kontakte bleiben"));
            }
            else if (jetzt.Titel != alt.Titel)
            {
                Pruefen(stand, alt.KontoTyp, alt.KontoName);
                gruppenVorab.Add(new GruppeUmbenennen(id, jetzt.Titel));
                eintraege.Add(new Planeintrag(GruppenName(alt), KontoText(alt.KontoTyp, alt.KontoName), $"umbenennen in „{jetzt.Titel}“"));
            }
        }

        var pakete = new List<IReadOnlyList<Aenderung>>();
        pakete.AddRange(gruppenVorab.Chunk(HoechstePaketgroesse));
        var aktuell = new List<Aenderung>();
        var gewicht = 0;
        foreach (var gruppe in jePerson.Values.Select(Ordnen))
        {
            var gruppengewicht = gruppe.Sum(Gewicht);
            if (gruppe.Count > HoechstePaketgroesse || gruppengewicht > HoechstesPaketgewicht)
                throw new InvalidOperationException("Eine Person hätte zu viele Änderungen für ein Paket; bitte in mehreren Schritten übertragen.");
            if (aktuell.Count + gruppe.Count > HoechstePaketgroesse || gewicht + gruppengewicht > HoechstesPaketgewicht)
            {
                pakete.Add(aktuell);
                aktuell = [];
                gewicht = 0;
            }
            aktuell.AddRange(gruppe);
            gewicht += gruppengewicht;
        }
        if (aktuell.Count > 0) pakete.Add(aktuell);
        pakete.AddRange(gruppenZuletzt.Chunk(HoechstePaketgroesse));
        return new Aenderungsplan(pakete, [.. eintraege.OrderBy(e => e.Person, StringComparer.CurrentCultureIgnoreCase)]);
    }

    /// <summary>Verweis, unter dem das Ergebnis die Kennung einer neuen Gruppe nennt.</summary>
    public static string GruppenRef(long vorlaeufigeId) => $"g{-vorlaeufigeId}";

    /// <summary>
    /// Ersetzt in Mitgliedschaften die vorläufige Kennung neuer Gruppen durch die Kennung, die die App beim Anlegen
    /// vergeben hat. <paramref name="kennungen"/> ordnet vorläufige (negative) Kennungen den echten zu.
    /// </summary>
    public static Aenderung GruppenEinsetzen(Aenderung aenderung, IReadOnlyDictionary<long, long> kennungen)
    {
        NeueDatenzeile Einsetzen(NeueDatenzeile zeile)
        {
            if (zeile.Mimetyp != Mimetypen.Gruppe || !long.TryParse(zeile.Werte.GetValueOrDefault("data1"), out var id) || id > 0) return zeile;
            if (!kennungen.TryGetValue(id, out var echt))
                throw new InvalidOperationException("Eine neue Gruppe wurde nicht angelegt; die Mitgliedschaft kann nicht übertragen werden.");
            var werte = new Dictionary<string, string?>(zeile.Werte, StringComparer.Ordinal) { ["data1"] = echt.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            return zeile with { Werte = werte };
        }
        return aenderung switch
        {
            RohkontaktAnlegen a => a with { Daten = [.. a.Daten.Select(Einsetzen)] },
            RohkontaktAendern { Hinzufuegen: { } h } a => a with { Hinzufuegen = [.. h.Select(Einsetzen)] },
            _ => aenderung,
        };
    }

    /// <summary>Anlegen vor Ändern vor Löschen, damit Daten nie nur in einer gelöschten Kopie stehen.</summary>
    private static List<Aenderung> Ordnen(List<Aenderung> gruppe) =>
        [.. gruppe.OrderBy(a => a switch { RohkontaktAnlegen => 0, RohkontaktAendern => 1, _ => 2 })];

    private static void Pruefen(Arbeitsstand stand, string typ, string name)
    {
        if (!stand.IstBeschreibbar(new KontoSchluessel(typ, name)))
            throw new InvalidOperationException("Der Plan würde ein Konto ändern, das eine andere App verwaltet.");
    }

    private static RohkontaktAendern? VergleicheAenderung(Rohkontakt alt, ArbeitsRohkontakt jetzt)
    {
        var alteZeilen = alt.Daten.ToDictionary(d => d.Id);
        var setzen = new List<GesetzteDatenzeile>();
        var hinzufuegen = new List<NeueDatenzeile>();
        foreach (var zeile in jetzt.Daten)
        {
            if (zeile.Id <= 0)
            {
                if (HatInhalt(zeile.Mimetyp, zeile.Werte))
                    hinzufuegen.Add(new NeueDatenzeile(zeile.Mimetyp, Bereinigt(zeile.Werte), zeile.Primaer));
                continue;
            }
            var vorher = alteZeilen[zeile.Id];
            if (Geleert(vorher, zeile)) continue;
            var werteGleich = Bereinigt(vorher.Werte).OrderBy(w => w.Key).SequenceEqual(Bereinigt(zeile.Werte).OrderBy(w => w.Key));
            if (!werteGleich || vorher.Primaer != zeile.Primaer)
                setzen.Add(new GesetzteDatenzeile(zeile.Id, AlleSpalten(vorher.Werte, zeile.Werte), vorher.Primaer != zeile.Primaer ? zeile.Primaer : null));
        }
        var behalten = jetzt.Daten.Where(d => d.Id > 0 && !Geleert(alteZeilen[d.Id], d)).Select(d => d.Id).ToHashSet();
        var entfernen = alt.Daten.Where(d => !behalten.Contains(d.Id)).Select(d => d.Id).ToList();
        bool? favorit = alt.Favorit != jetzt.Favorit ? jetzt.Favorit : null;
        if (setzen.Count == 0 && hinzufuegen.Count == 0 && entfernen.Count == 0 && favorit is null && jetzt.FotoVon is null) return null;
        return new RohkontaktAendern(alt.Id, alt.Version, favorit,
            setzen.Count > 0 ? setzen : null, hinzufuegen.Count > 0 ? hinzufuegen : null, entfernen.Count > 0 ? entfernen : null, jetzt.FotoVon);
    }

    /// <summary>
    /// Eine Angabe, die in Kontaktkur geleert wurde, wird entfernt statt mit leerem Wert gespeichert. Leere Angaben, die
    /// das Handy selbst anlegt (Samsung etwa leere Notizen und Spitznamen), waren nie belegt und bleiben unberührt.
    /// </summary>
    private static bool Geleert(Datenzeile vorher, ArbeitsDatenzeile jetzt) =>
        IstLeerbar(jetzt.Mimetyp) && !HatInhalt(jetzt.Mimetyp, jetzt.Werte) && HatInhalt(vorher.Mimetyp, vorher.Werte);

    /// <summary>Arten, die sich in Kontaktkur leeren lassen; andere (etwa Fotos mit nur Binärdaten) gelten nie als leer.</summary>
    private static bool IstLeerbar(string mimetyp) => mimetyp is Mimetypen.Name or Mimetypen.Organisation or Mimetypen.Telefon
        or Mimetypen.Email or Mimetypen.Notiz or Mimetypen.Webseite or Mimetypen.Spitzname or Mimetypen.Adresse
        or Mimetypen.Ereignis or Mimetypen.Beziehung;

    /// <summary>Gewicht einer Änderung nach dem Vertrag: 1 plus die Zahl ihrer Datenzeilen.</summary>
    public static int Gewicht(Aenderung aenderung) => 1 + aenderung switch
    {
        RohkontaktAnlegen anlegen => anlegen.Daten.Count,
        RohkontaktAendern aendern => (aendern.Setzen?.Count ?? 0) + (aendern.Hinzufuegen?.Count ?? 0) + (aendern.Entfernen?.Count ?? 0),
        _ => 0,
    };

    /// <summary>Eine Angabe zählt erst mit Hauptwert; Namen auch mit einzelnen Namensteilen, Firmen auch nur mit Position.</summary>
    private static bool HatInhalt(string mimetyp, IReadOnlyDictionary<string, string?> werte)
    {
        bool Belegt(string spalte) => !string.IsNullOrWhiteSpace(werte.GetValueOrDefault(spalte));
        return mimetyp switch
        {
            Mimetypen.Name => new[] { "data1", "data2", "data3", "data4", "data5", "data6" }.Any(Belegt),
            Mimetypen.Organisation => Belegt("data1") || Belegt("data4") || Belegt("data5"),
            Mimetypen.Telefon or Mimetypen.Email or Mimetypen.Notiz or Mimetypen.Webseite or Mimetypen.Spitzname
                or Mimetypen.Adresse or Mimetypen.Ereignis or Mimetypen.Beziehung or Mimetypen.Messenger or Mimetypen.Sip => Belegt("data1"),
            // Unbekannte Arten (etwa Samsung- oder App-eigene) gelten mit jeder belegten Spalte als vorhanden.
            _ => werte.Keys.Any(Belegt),
        };
    }

    /// <summary>Nur belegte Spalten data1 bis data14; leere Texte zählen als nicht belegt.</summary>
    private static Dictionary<string, string?> Bereinigt(IReadOnlyDictionary<string, string?> werte) =>
        werte.Where(w => !string.IsNullOrEmpty(w.Value) && IstDatenspalte(w.Key)).ToDictionary(w => w.Key, w => w.Value, StringComparer.Ordinal);

    /// <summary>Beim Setzen alle bisher belegten Spalten nennen, geleerte ausdrücklich mit null.</summary>
    private static Dictionary<string, string?> AlleSpalten(IReadOnlyDictionary<string, string?> vorher, IReadOnlyDictionary<string, string?> jetzt)
    {
        var ergebnis = Bereinigt(jetzt);
        foreach (var spalte in Bereinigt(vorher).Keys)
            ergebnis.TryAdd(spalte, null);
        return ergebnis;
    }

    private static bool IstDatenspalte(string spalte) =>
        spalte.StartsWith("data", StringComparison.Ordinal) && int.TryParse(spalte.AsSpan(4), out var n) && n is >= 1 and <= 14;

    private static string Beschreiben(IEnumerable<string> mimetypen) =>
        string.Join(", ", mimetypen.GroupBy(m => m).Select(g => g.Count() > 1 ? $"{g.Count()}× {Mimetypen.Anzeigename(g.Key)}" : Mimetypen.Anzeigename(g.Key)));

    private static string BeschreibeAenderung(RohkontaktAendern a)
    {
        var teile = new List<string>();
        if (a.Setzen is { Count: > 0 } s) teile.Add($"{Core.Anzahl.Text(s.Count, "Angabe", "Angaben")} ändern");
        if (a.Hinzufuegen is { Count: > 0 } h) teile.Add($"ergänzen: {Beschreiben(h.Select(x => x.Mimetyp))}");
        if (a.Entfernen is { Count: > 0 } e) teile.Add($"{Core.Anzahl.Text(e.Count, "Angabe", "Angaben")} entfernen");
        if (a.Favorit is { } f) teile.Add(f ? "als Favorit markieren" : "nicht mehr Favorit");
        if (a.FotoVon is not null) teile.Add("Foto übernehmen");
        return string.Join("; ", teile);
    }
}
