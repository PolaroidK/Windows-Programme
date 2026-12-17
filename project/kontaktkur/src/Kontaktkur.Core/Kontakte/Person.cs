namespace Kontaktkur.Core.Kontakte;

/// <summary>Eine Person mit allen ihren Rohkontakten über alle Konten.</summary>
public sealed class Person(long id, IReadOnlyList<ArbeitsRohkontakt> rohkontakte)
{
    public long Id { get; } = id;

    public IReadOnlyList<ArbeitsRohkontakt> Rohkontakte { get; } = rohkontakte;

    public IEnumerable<ArbeitsDatenzeile> Daten(string mimetyp) =>
        Rohkontakte.SelectMany(r => r.Daten).Where(d => d.Mimetyp == mimetyp);

    /// <summary>Anzeigename aus dem vollständigsten Namen; ohne Namen die erste Nummer oder Mailadresse.</summary>
    public string Anzeigename =>
        Daten(Mimetypen.Name).Select(Felder.Anzeigename).Where(n => n.Length > 0).OrderByDescending(n => n.Length).FirstOrDefault()
        ?? Daten(Mimetypen.Telefon).Select(d => d.Wert("data1")).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
        ?? Daten(Mimetypen.Email).Select(d => d.Wert("data1")).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
        ?? "(ohne Namen)";

    public IReadOnlyList<string> Telefonnummern =>
        [.. Daten(Mimetypen.Telefon).Select(d => d.Wert("data1")?.Trim() ?? "").Where(n => n.Length > 0).Distinct()];

    public IReadOnlyList<string> Emails =>
        [.. Daten(Mimetypen.Email).Select(d => d.Wert("data1")?.Trim() ?? "").Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

    public IReadOnlyList<KontoSchluessel> Konten => [.. Rohkontakte.Select(r => r.Konto).Distinct()];
}

/// <summary>Lesen und Schreiben der Spalten bekannter Datenarten.</summary>
public static class Felder
{
    /// <summary>StructuredName: data1 Anzeigename, data2 Vorname, data3 Nachname, data5 zweiter Vorname.</summary>
    public static string Anzeigename(ArbeitsDatenzeile name)
    {
        var anzeige = name.Wert("data1")?.Trim();
        if (!string.IsNullOrEmpty(anzeige)) return anzeige;
        return string.Join(' ', new[] { name.Wert("data4"), name.Wert("data2"), name.Wert("data5"), name.Wert("data3"), name.Wert("data6") }
            .Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!.Trim()));
    }

    /// <summary>Namensteile in StructuredName: Titel, Vorname, zweiter Vorname, Nachname, Namenszusatz.</summary>
    public static readonly IReadOnlyList<Teilfeld> Namensteile =
    [
        new("data4", "Titel"), new("data2", "Vorname"), new("data5", "Zweiter Vorname"), new("data3", "Nachname"), new("data6", "Namenszusatz"),
    ];

    /// <summary>Setzt Vor- und Nachname und den daraus gebildeten Anzeigenamen; die übrigen Namensteile bleiben.</summary>
    public static void NameSetzen(ArbeitsDatenzeile name, string vorname, string nachname)
    {
        name.Werte["data2"] = Leer(vorname);
        name.Werte["data3"] = Leer(nachname);
        AnzeigenameBilden(name);
    }

    /// <summary>Setzt einen Namensteil (data2 bis data6) und bildet den Anzeigenamen neu.</summary>
    public static void NamensteilSetzen(ArbeitsDatenzeile name, string spalte, string? wert)
    {
        if (!Namensteile.Any(t => t.Spalte == spalte)) throw new ArgumentException($"{spalte} ist kein Namensteil.", nameof(spalte));
        name.Werte[spalte] = Leer(wert);
        AnzeigenameBilden(name);
    }

    private static void AnzeigenameBilden(ArbeitsDatenzeile name)
    {
        name.Werte["data1"] = Leer(string.Join(' ', new[] { "data4", "data2", "data5", "data3", "data6" }
            .Select(name.Wert).Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!.Trim())));
        // Phonetische und alternative Formen passen nicht mehr zum neuen Namen.
        foreach (var spalte in new[] { "data7", "data8", "data9", "data10", "data11" }) name.Werte.Remove(spalte);
    }

    /// <summary>Vergleichsschlüssel einer Datenzeile, um gleiche Angaben beim Zusammenführen nur einmal zu übernehmen.</summary>
    public static string Vergleichsschluessel(ArbeitsDatenzeile zeile, Telefonnummern nummern) => zeile.Mimetyp switch
    {
        Mimetypen.Telefon => zeile.Mimetyp + "|" + nummern.Vergleichsform(zeile.Wert("data1")),
        Mimetypen.Name => zeile.Mimetyp,
        _ => zeile.Mimetyp + "|" + (zeile.Wert("data1") ?? "").Trim().ToLowerInvariant(),
    };

    private static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
