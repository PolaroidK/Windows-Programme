namespace Kontaktkur.Core.Kontakte;

/// <summary>
/// Führt Rohkontakte im Arbeitsstand zu genau einem Rohkontakt im Zielkonto zusammen. Gilt für das Zusammenführen
/// von Dubletten ebenso wie für den Umzug in ein Konto. Rohkontakte nicht beschreibbarer Konten (etwa WhatsApp)
/// bleiben unverändert bestehen; Android verknüpft sie weiter mit der Person.
/// </summary>
public sealed class Zusammenfuehrung(Arbeitsstand stand, Telefonnummern nummern)
{
    /// <summary>
    /// Führt die beschreibbaren Rohkontakte der genannten Personen im Zielkonto zusammen und gibt den Zielrohkontakt
    /// zurück; null, wenn keine Person beschreibbare Rohkontakte besitzt.
    /// </summary>
    public ArbeitsRohkontakt? Zusammenfuehren(IReadOnlyCollection<long> personIds, KontoSchluessel ziel)
    {
        if (!stand.IstBeschreibbar(ziel)) throw new InvalidOperationException("In das Zielkonto darf Kontaktkur nicht schreiben.");
        var personId = personIds.First();
        var alle = stand.Rohkontakte.Where(r => personIds.Contains(r.PersonId)).ToList();
        var quellen = alle.Where(stand.IstBeschreibbar).ToList();
        if (quellen.Count == 0) return null;

        // Ein vorhandener Rohkontakt im Zielkonto bleibt erhalten (Kennung, Gruppen, Synchronisierung); sonst ein neuer.
        var zielRoh = quellen.Where(r => r.Konto == ziel).OrderBy(r => r.IstNeu).ThenBy(r => r.Id).FirstOrDefault();
        if (zielRoh is null)
        {
            zielRoh = stand.NeuerRohkontakt(ziel, personId);
            zielRoh.FotoVon = quellen.Where(r => !r.IstNeu && r.FotoVorhanden).Select(r => (long?)r.Id).FirstOrDefault();
        }

        var vorhanden = zielRoh.Daten.Select(d => Felder.Vergleichsschluessel(d, nummern)).ToHashSet(StringComparer.Ordinal);
        foreach (var quelle in quellen.Where(q => q != zielRoh))
        {
            foreach (var zeile in quelle.Daten.Where(d => Mimetypen.Uebertragbar.Contains(d.Mimetyp)))
            {
                if (zeile.Mimetyp == Mimetypen.Name)
                {
                    NamenUebernehmen(zielRoh, zeile);
                    continue;
                }
                if (vorhanden.Add(Felder.Vergleichsschluessel(zeile, nummern)))
                    zielRoh.Daten.Add(zeile.AlsNeu());
            }
            Gruppenzuordnung.Uebernehmen(quelle.Daten, stand.Gruppen, stand, zielRoh);
            zielRoh.Favorit |= quelle.Favorit;
            // Ein Foto der Kopie geht nicht verloren: Ein Ziel ohne Foto übernimmt das erste vorhandene.
            if (!zielRoh.FotoVorhanden && zielRoh.FotoVon is null && !quelle.IstNeu && quelle.FotoVorhanden) zielRoh.FotoVon = quelle.Id;
            quelle.PersonId = personId;
            stand.Loeschen(quelle);
        }

        foreach (var roh in alle) roh.PersonId = personId;
        zielRoh.PersonId = personId;
        foreach (var art in zielRoh.Daten.GroupBy(d => d.Mimetyp))
            if (art.Count(d => d.Primaer) > 1)
                foreach (var weitere in art.Where(d => d.Primaer).Skip(1)) weitere.Primaer = false;
        return zielRoh;
    }

    /// <summary>Zieht jede Person mit beschreibbaren Rohkontakten außerhalb des Zielkontos dorthin um.</summary>
    public int AlleUmziehen(KontoSchluessel ziel)
    {
        var betroffen = stand.Rohkontakte
            .Where(r => stand.IstBeschreibbar(r) && r.Konto != ziel)
            .Select(r => r.PersonId).Distinct().ToList();
        foreach (var personId in betroffen) Zusammenfuehren([personId], ziel);
        return betroffen.Count;
    }

    /// <summary>Behält den vollständigeren Namen: den mit mehr Namensteilen, bei Gleichstand den längeren.</summary>
    private static void NamenUebernehmen(ArbeitsRohkontakt ziel, ArbeitsDatenzeile name)
    {
        var bisher = ziel.Daten.FirstOrDefault(d => d.Mimetyp == Mimetypen.Name);
        if (bisher is null)
        {
            ziel.Daten.Add(name.AlsNeu());
            return;
        }
        if (Gewicht(name).CompareTo(Gewicht(bisher)) <= 0) return;
        foreach (var spalte in bisher.Werte.Keys.ToList()) bisher.Werte[spalte] = null;
        foreach (var (spalte, wert) in name.Werte) bisher.Werte[spalte] = wert;
    }

    private static (int Teile, int Laenge) Gewicht(ArbeitsDatenzeile name)
    {
        var anzeige = Felder.Anzeigename(name);
        return (anzeige.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, anzeige.Length);
    }
}
