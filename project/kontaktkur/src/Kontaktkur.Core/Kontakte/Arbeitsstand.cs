using Kontaktkur.Core.Protokoll;

namespace Kontaktkur.Core.Kontakte;

/// <summary>Bearbeitbare Datenzeile. Id kleiner oder gleich 0 bedeutet neu angelegt.</summary>
public sealed class ArbeitsDatenzeile
{
    public ArbeitsDatenzeile(long id, string mimetyp, IReadOnlyDictionary<string, string?> werte, bool primaer)
    {
        Id = id;
        Mimetyp = mimetyp;
        Werte = new Dictionary<string, string?>(werte, StringComparer.Ordinal);
        Primaer = primaer;
    }

    public long Id { get; }

    public string Mimetyp { get; }

    public Dictionary<string, string?> Werte { get; }

    public bool Primaer { get; set; }

    public string? Wert(string spalte) => Werte.GetValueOrDefault(spalte);

    public ArbeitsDatenzeile AlsNeu() => new(0, Mimetyp, Werte, Primaer);
}

/// <summary>Bearbeitbarer Rohkontakt. Id kleiner 0 bedeutet neu angelegt; PersonId fasst Rohkontakte einer Person zusammen.</summary>
public sealed class ArbeitsRohkontakt
{
    public required long Id { get; init; }

    public required long PersonId { get; set; }

    public required string KontoTyp { get; init; }

    public required string KontoName { get; init; }

    public long Version { get; init; }

    public bool Favorit { get; set; }

    public bool FotoVorhanden { get; init; }

    /// <summary>Rohkontakt auf dem Gerät, dessen Foto dieser Rohkontakt übernimmt (beim Anlegen oder Zusammenführen).</summary>
    public long? FotoVon { get; set; }

    public List<ArbeitsDatenzeile> Daten { get; } = [];

    public bool IstNeu => Id < 0;

    public KontoSchluessel Konto => new(KontoTyp, KontoName);
}

public readonly record struct KontoSchluessel(string Typ, string Name);

/// <summary>
/// Arbeitsstand aller Kontakte: wird aus dem gelesenen Ausgangsstand erzeugt und von Bearbeiten, Zusammenführen,
/// Umziehen und Wiederherstellen verändert. Der Änderungsplan vergleicht ihn mit dem Ausgangsstand.
/// </summary>
public sealed class Arbeitsstand
{
    private long _naechsteNeueId = -1;
    private long _naechsteGruppenId = -1;
    private readonly List<Gruppe> _gruppen;

    public Arbeitsstand(KontakteAntwort ausgangsstand)
    {
        Ausgangsstand = ausgangsstand;
        Konten = ausgangsstand.Konten;
        _gruppen = [.. ausgangsstand.Gruppen];
        foreach (var roh in ausgangsstand.Rohkontakte)
        {
            var arbeit = new ArbeitsRohkontakt
            {
                Id = roh.Id,
                PersonId = roh.KontaktId,
                KontoTyp = roh.KontoTyp,
                KontoName = roh.KontoName,
                Version = roh.Version,
                Favorit = roh.Favorit,
                FotoVorhanden = roh.FotoVorhanden,
            };
            arbeit.Daten.AddRange(roh.Daten.Select(d => new ArbeitsDatenzeile(d.Id, d.Mimetyp, d.Werte, d.Primaer)));
            Rohkontakte.Add(arbeit);
        }
    }

    public KontakteAntwort Ausgangsstand { get; }

    public IReadOnlyList<Konto> Konten { get; }

    /// <summary>Gruppen im Arbeitsstand; neu angelegte haben eine Kennung kleiner 0.</summary>
    public IReadOnlyList<Gruppe> Gruppen => _gruppen;

    public IEnumerable<Gruppe> GruppenVon(KontoSchluessel konto) =>
        Gruppen.Where(g => g.KontoTyp == konto.Typ && g.KontoName == konto.Name);

    public List<ArbeitsRohkontakt> Rohkontakte { get; } = [];

    /// <summary>Entfernte Rohkontakte des Ausgangsstands und die Person, zu der sie zuletzt gehörten.</summary>
    public IReadOnlyDictionary<long, long> PersonDerEntfernten => _personDerEntfernten;

    private readonly Dictionary<long, long> _personDerEntfernten = [];

    public bool IstBeschreibbar(KontoSchluessel konto) =>
        Konten.Any(k => k.KontoTyp == konto.Typ && k.KontoName == konto.Name && k.Beschreibbar);

    public bool IstBeschreibbar(ArbeitsRohkontakt roh) => IstBeschreibbar(roh.Konto);

    public Konto? KontoZu(KontoSchluessel schluessel) =>
        Konten.FirstOrDefault(k => k.KontoTyp == schluessel.Typ && k.KontoName == schluessel.Name);

    /// <summary>Personen wie auf dem Gerät: Rohkontakte mit gleicher PersonId.</summary>
    public IReadOnlyList<Person> Personen() =>
        [.. Rohkontakte.GroupBy(r => r.PersonId).Select(g => new Person(g.Key, [.. g])).OrderBy(p => p.Anzeigename, StringComparer.CurrentCultureIgnoreCase)];

    public ArbeitsRohkontakt NeuerRohkontakt(KontoSchluessel konto, long personId)
    {
        if (!IstBeschreibbar(konto)) throw new InvalidOperationException("In dieses Konto darf Kontaktkur nicht schreiben.");
        var neu = new ArbeitsRohkontakt { Id = _naechsteNeueId--, PersonId = personId, KontoTyp = konto.Typ, KontoName = konto.Name };
        // Google zeigt nur Kontakte in „Meine Kontakte“ in der normalen Liste; neue Einträge kommen darum dorthin.
        if (GruppenVon(konto).FirstOrDefault(g => g.SystemId == Gruppenzuordnung.MeineKontakte) is { } standard)
            neu.Daten.Add(Gruppenzuordnung.Mitgliedschaft(standard));
        Rohkontakte.Add(neu);
        return neu;
    }

    public Gruppe GruppeAnlegen(KontoSchluessel konto, string titel)
    {
        if (!IstBeschreibbar(konto)) throw new InvalidOperationException("In diesem Konto kann Kontaktkur keine Gruppen anlegen.");
        var gruppe = new Gruppe(_naechsteGruppenId--, konto.Typ, konto.Name, Gruppentitel(konto, titel, null), null);
        _gruppen.Add(gruppe);
        return gruppe;
    }

    public Gruppe GruppeUmbenennen(Gruppe gruppe, string titel)
    {
        var index = Veraenderbar(gruppe);
        var neu = gruppe with { Titel = Gruppentitel(new KontoSchluessel(gruppe.KontoTyp, gruppe.KontoName), titel, gruppe.Id) };
        _gruppen[index] = neu;
        return neu;
    }

    /// <summary>
    /// Entfernt eine Gruppe. Mitgliedschaften in einer noch nicht übertragenen Gruppe fallen gleich weg; bei einer
    /// Gruppe auf dem Gerät entfernt sie die App beim Löschen der Gruppe.
    /// </summary>
    public void GruppeLoeschen(Gruppe gruppe)
    {
        _gruppen.RemoveAt(Veraenderbar(gruppe));
        if (gruppe.Id > 0) return;
        foreach (var roh in Rohkontakte) Gruppenzuordnung.Setzen(roh, gruppe, false);
    }

    private int Veraenderbar(Gruppe gruppe)
    {
        var index = _gruppen.FindIndex(g => g.Id == gruppe.Id);
        if (index < 0) throw new InvalidOperationException("Diese Gruppe gibt es nicht mehr.");
        if (Gruppenzuordnung.IstSystemgruppe(_gruppen[index])) throw new InvalidOperationException("Diese Gruppe gibt das Konto vor; sie lässt sich nicht ändern.");
        if (!IstBeschreibbar(new KontoSchluessel(gruppe.KontoTyp, gruppe.KontoName)))
            throw new InvalidOperationException("Gruppen dieses Kontos verwaltet eine andere App.");
        return index;
    }

    private string Gruppentitel(KontoSchluessel konto, string titel, long? eigeneId)
    {
        var sauber = titel.Trim();
        if (sauber.Length == 0) throw new InvalidOperationException("Bitte einen Namen für die Gruppe eingeben.");
        if (sauber.Length > Gruppenzuordnung.HoechsteTitellaenge) throw new InvalidOperationException("Der Name der Gruppe ist zu lang.");
        if (GruppenVon(konto).Any(g => g.Id != eigeneId && string.Equals(Gruppenzuordnung.Anzeigename(g), sauber, StringComparison.CurrentCultureIgnoreCase)))
            throw new InvalidOperationException($"Eine Gruppe „{sauber}“ gibt es in diesem Konto schon.");
        return sauber;
    }

    public void Loeschen(ArbeitsRohkontakt roh)
    {
        if (!IstBeschreibbar(roh)) throw new InvalidOperationException("Kontakte dieses Kontos verwaltet eine andere App; Kontaktkur löscht sie nicht.");
        if (Rohkontakte.Remove(roh) && !roh.IstNeu) _personDerEntfernten[roh.Id] = roh.PersonId;
    }
}
