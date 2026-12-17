using Kontaktkur.Core.Protokoll;

namespace Kontaktkur.Core.Kontakte;

/// <summary>
/// Gruppen gehören zu einem Konto. Wandert ein Eintrag in ein anderes Konto, nimmt er seine Gruppen dorthin mit,
/// soweit das Zielkonto eine Gruppe mit gleicher Systemkennung oder gleichem Namen hat.
/// </summary>
public static class Gruppenzuordnung
{
    /// <summary>Systemkennung von „Meine Kontakte“ bei Google.</summary>
    public const string MeineKontakte = "Contacts";

    /// <summary>Systemkennung der Favoritengruppe; Favoriten pflegt Kontaktkur über das Favoritenkennzeichen.</summary>
    public const string Favoriten = "Starred";

    /// <summary>Titel der Favoritengruppe bei Google, die auf manchen Geräten ohne Systemkennung ankommt.</summary>
    public const string FavoritenTitel = "Starred in Android";

    /// <summary>Höchste Länge eines Gruppennamens nach dem Vertrag.</summary>
    public const int HoechsteTitellaenge = 1024;

    public static bool IstFavoritengruppe(Gruppe gruppe) => gruppe.SystemId == Favoriten || gruppe.Titel == FavoritenTitel;

    /// <summary>Gruppen, die das Konto selbst vorgibt; Kontaktkur benennt sie weder um noch löscht es sie.</summary>
    public static bool IstSystemgruppe(Gruppe gruppe) => gruppe.SystemId is not null || IstFavoritengruppe(gruppe);

    public static ArbeitsDatenzeile Mitgliedschaft(Gruppe gruppe) =>
        new(0, Mimetypen.Gruppe, new Dictionary<string, string?> { ["data1"] = gruppe.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) }, false);

    public static long? GruppenId(ArbeitsDatenzeile zeile) =>
        zeile.Mimetyp == Mimetypen.Gruppe && long.TryParse(zeile.Wert("data1"), out var id) ? id : null;

    public static bool IstMitglied(ArbeitsRohkontakt roh, Gruppe gruppe) => roh.Daten.Any(d => GruppenId(d) == gruppe.Id);

    /// <summary>Lesbarer Name; Systemgruppen von Google heißen wie in Google Kontakte.</summary>
    public static string Anzeigename(Gruppe gruppe) => gruppe.SystemId switch
    {
        MeineKontakte => "Meine Kontakte",
        "Friends" => "Freunde",
        "Family" => "Familie",
        "Coworkers" => "Kollegen",
        _ => gruppe.Titel,
    };

    /// <summary>Gruppen, die der Editor zur Auswahl zeigt: alle des Kontos außer der Favoritengruppe.</summary>
    public static IEnumerable<Gruppe> Waehlbar(Arbeitsstand stand, KontoSchluessel konto) =>
        stand.GruppenVon(konto).Where(g => !IstFavoritengruppe(g)).OrderBy(g => g.SystemId is null).ThenBy(Anzeigename, StringComparer.CurrentCultureIgnoreCase);

    public static void Setzen(ArbeitsRohkontakt roh, Gruppe gruppe, bool mitglied)
    {
        var vorhanden = roh.Daten.Where(d => GruppenId(d) == gruppe.Id).ToList();
        if (mitglied && vorhanden.Count == 0) roh.Daten.Add(Mitgliedschaft(gruppe));
        if (!mitglied) foreach (var zeile in vorhanden) roh.Daten.Remove(zeile);
    }

    /// <summary>Überträgt Mitgliedschaften aus <paramref name="quelle"/> (mit den Gruppen ihres Stands) auf <paramref name="ziel"/>.</summary>
    public static void Uebernehmen(IEnumerable<ArbeitsDatenzeile> quelle, IReadOnlyList<Gruppe> quellgruppen, Arbeitsstand stand, ArbeitsRohkontakt ziel)
    {
        var zielgruppen = stand.GruppenVon(ziel.Konto).ToList();
        foreach (var id in quelle.Select(GruppenId).OfType<long>())
        {
            if (quellgruppen.FirstOrDefault(g => g.Id == id) is not { } herkunft) continue;
            var passend = herkunft.SystemId is { } system
                ? zielgruppen.FirstOrDefault(g => g.SystemId == system)
                : zielgruppen.FirstOrDefault(g => g.SystemId is null && string.Equals(g.Titel.Trim(), herkunft.Titel.Trim(), StringComparison.CurrentCultureIgnoreCase));
            if (passend is not null) Setzen(ziel, passend, true);
        }
    }
}
