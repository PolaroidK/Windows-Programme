namespace Kontaktkur.Core.Kontakte;

/// <summary>Vermutlich dieselbe Person mehrfach, mit den Gründen für die Vermutung.</summary>
public sealed record Dublette(IReadOnlyList<Person> Personen, IReadOnlyList<string> Gruende);

/// <summary>
/// Findet Personen, die mehrfach gespeichert sind: getrennte Personen mit derselben Telefonnummer, derselben
/// Mailadresse oder demselben vollständigen Namen, und Personen, die Android schon verknüpft hat, die aber mehrere
/// beschreibbare Einträge besitzen (etwa Kopien im Gerät und in Google). Gruppen werden transitiv gebildet;
/// zusammengeführt wird nur nach Bestätigung. Einträge anderer Apps wie WhatsApp zählen nicht als Kopie.
/// </summary>
public sealed class DublettenSuche(Telefonnummern nummern)
{
    public IReadOnlyList<Dublette> Suchen(Arbeitsstand stand)
    {
        var personen = stand.Personen();
        var kopien = personen.ToDictionary(p => p.Id, p => p.Rohkontakte.Count(stand.IstBeschreibbar));
        var eltern = personen.ToDictionary(p => p.Id, p => p.Id);
        var gruende = new Dictionary<long, SortedSet<string>>();

        long Wurzel(long id)
        {
            while (eltern[id] != id) id = eltern[id] = eltern[eltern[id]];
            return id;
        }

        void Verbinden(IReadOnlyList<long> ids, string grund)
        {
            if (ids.Count < 2) return;
            foreach (var id in ids.Skip(1)) eltern[Wurzel(id)] = Wurzel(ids[0]);
            foreach (var id in ids)
            {
                if (!gruende.TryGetValue(id, out var liste)) gruende[id] = liste = new SortedSet<string>(StringComparer.Ordinal);
                liste.Add(grund);
            }
        }

        foreach (var gruppe in personen
                     .SelectMany(p => p.Telefonnummern.Select(n => (Schluessel: nummern.Vergleichsform(n), Anzeige: n, p.Id)))
                     .Where(e => e.Schluessel.Length >= 5)
                     .GroupBy(e => e.Schluessel))
            Verbinden([.. gruppe.Select(e => e.Id).Distinct()], $"gleiche Nummer {gruppe.First().Anzeige}");

        foreach (var gruppe in personen
                     .SelectMany(p => p.Emails.Select(m => (Schluessel: m.ToLowerInvariant(), p.Id)))
                     .GroupBy(e => e.Schluessel))
            Verbinden([.. gruppe.Select(e => e.Id).Distinct()], $"gleiche E-Mail {gruppe.Key}");

        foreach (var gruppe in personen
                     .Select(p => (Schluessel: NamensSchluessel(p.Anzeigename), p.Id))
                     .Where(e => e.Schluessel.Contains(' '))
                     .GroupBy(e => e.Schluessel))
            Verbinden([.. gruppe.Select(e => e.Id).Distinct()], "gleicher Name");

        foreach (var person in personen.Where(p => kopien[p.Id] > 1))
        {
            if (!gruende.TryGetValue(person.Id, out var liste)) gruende[person.Id] = liste = new SortedSet<string>(StringComparer.Ordinal);
            liste.Add($"{kopien[person.Id]} Einträge derselben Person");
        }

        return [.. personen
            .GroupBy(p => Wurzel(p.Id))
            .Where(g => g.Count() > 1 || kopien[g.First().Id] > 1)
            .Select(g => new Dublette(
                [.. g.OrderBy(p => p.Anzeigename, StringComparer.CurrentCultureIgnoreCase)],
                [.. g.SelectMany(p => gruende.GetValueOrDefault(p.Id) ?? []).Distinct()]))
            .OrderBy(d => d.Personen[0].Anzeigename, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Kleinschreibung, Umlaute vereinheitlicht, Satzzeichen entfernt, Namensteile sortiert („Muster, Erika“ = „Erika Muster“).</summary>
    internal static string NamensSchluessel(string name)
    {
        var teile = name.ToLowerInvariant()
            .Replace("ä", "ae", StringComparison.Ordinal).Replace("ö", "oe", StringComparison.Ordinal)
            .Replace("ü", "ue", StringComparison.Ordinal).Replace("ß", "ss", StringComparison.Ordinal)
            .Split([' ', ',', '.', '-', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .Order(StringComparer.Ordinal);
        return string.Join(' ', teile);
    }
}
