using Kontaktkur.Core.Kontakte;
using Kontaktkur.Core.Protokoll;

namespace Kontaktkur.Core.Sicherung;

/// <summary>
/// Stellt aus einer Sicherung die Rohkontakte wieder her, die auf dem Gerät fehlen. Vorhandene Kontakte werden nicht
/// überschrieben und nichts wird gelöscht; wiederhergestellt wird in das ursprüngliche Konto, sofern es noch
/// beschreibbar vorhanden ist, sonst in das gewählte Ersatzkonto.
/// </summary>
public static class Wiederherstellung
{
    public sealed record Ergebnis(int Wiederhergestellt, int OhneZielkonto);

    public static Ergebnis Vorbereiten(Arbeitsstand stand, Sicherungsstand sicherung, KontoSchluessel? ersatzkonto)
    {
        var vorhanden = stand.Ausgangsstand.Rohkontakte.Select(r => (r.Id, r.KontoTyp, r.KontoName)).ToHashSet();
        // Bereits in diesem Arbeitsstand vorgemerkte Wiederherstellungen nicht doppelt anlegen.
        var vorgemerkt = stand.Rohkontakte.Where(r => r.IstNeu).Select(r => r.PersonId).ToHashSet();
        int wiederhergestellt = 0, ohneZiel = 0;
        foreach (var roh in sicherung.Rohkontakte)
        {
            var konto = new KontoSchluessel(roh.KontoTyp, roh.KontoName);
            var warBeschreibbar = sicherung.Konten.Any(k => k.KontoTyp == roh.KontoTyp && k.KontoName == roh.KontoName && k.Beschreibbar);
            if (!warBeschreibbar || vorhanden.Contains((roh.Id, roh.KontoTyp, roh.KontoName)) || vorgemerkt.Contains(Kennung(roh))) continue;
            var ziel = stand.IstBeschreibbar(konto) ? konto : ersatzkonto;
            if (ziel is null || !stand.IstBeschreibbar(ziel.Value))
            {
                ohneZiel++;
                continue;
            }
            var daten = roh.Daten.Where(d => Mimetypen.Uebertragbar.Contains(d.Mimetyp)).ToList();
            if (daten.Count == 0) continue;
            var neu = stand.NeuerRohkontakt(ziel.Value, Kennung(roh));
            neu.Favorit = roh.Favorit;
            neu.Daten.AddRange(daten.Select(d => new ArbeitsDatenzeile(0, d.Mimetyp, d.Werte, d.Primaer)));
            var mitgliedschaften = roh.Daten.Where(d => d.Mimetyp == Mimetypen.Gruppe).Select(d => new ArbeitsDatenzeile(d.Id, d.Mimetyp, d.Werte, d.Primaer));
            Gruppenzuordnung.Uebernehmen(mitgliedschaften, sicherung.Gruppen, stand, neu);
            wiederhergestellt++;
        }
        return new Ergebnis(wiederhergestellt, ohneZiel);
    }

    /// <summary>Eigene Personenkennung je wiederhergestelltem Rohkontakt, getrennt von den Kennungen des Geräts.</summary>
    private static long Kennung(Rohkontakt roh) => -1_000_000_000L - roh.Id;
}
