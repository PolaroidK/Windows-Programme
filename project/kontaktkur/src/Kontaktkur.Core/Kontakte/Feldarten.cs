using System.Globalization;

namespace Kontaktkur.Core.Kontakte;

/// <summary>Eine bearbeitbare Spalte einer Angabe, etwa die Postleitzahl einer Adresse.</summary>
public sealed record Teilfeld(string Spalte, string Beschriftung, Teilfeldformat Format = Teilfeldformat.Text);

public enum Teilfeldformat
{
    Text,
    Mehrzeilig,
    /// <summary>Datum: angezeigt als TT.MM.JJJJ oder TT.MM., gespeichert wie bei Android als JJJJ-MM-TT oder --MM-TT.</summary>
    Datum,
}

/// <summary>Art einer Angabe wie bei Android; Wert ist der Code in data2, 0 steht für eine eigene Bezeichnung in data3.</summary>
public sealed record Angabentyp(string Wert, string Anzeige)
{
    public override string ToString() => Anzeige;
}

/// <summary>Bearbeitbare Art von Angaben mit ihren Teilfeldern und Typen, wie sie Android und Samsung anbieten.</summary>
public sealed record Feldart(string Mimetyp, string Anzeige, IReadOnlyList<Teilfeld> Teilfelder, IReadOnlyList<Angabentyp> Typen, string? Standardtyp)
{
    public bool HatTypen => Typen.Count > 0;
}

/// <summary>Alle Angaben, die Kontaktkur bearbeiten kann. Name und Gruppen haben eigene Bereiche im Editor.</summary>
public static class Feldarten
{
    private const string Eigene = "0";

    public static readonly Feldart Telefon = new(Mimetypen.Telefon, "Telefon", [new("data1", "")],
    [
        new("2", "Mobil"), new("1", "Privat"), new("3", "Geschäftlich"), new("12", "Hauptnummer"),
        new("4", "Fax geschäftlich"), new("5", "Fax privat"), new("6", "Pager"), new("7", "Sonstige"),
    ], "2");

    public static readonly Feldart Email = new(Mimetypen.Email, "E-Mail", [new("data1", "")],
        [new("1", "Privat"), new("2", "Geschäftlich"), new("4", "Mobil"), new("3", "Sonstige")], "1");

    public static readonly Feldart Adresse = new(Mimetypen.Adresse, "Adresse",
    [
        new("data4", "Straße"), new("data9", "PLZ"), new("data7", "Ort"), new("data8", "Region"), new("data10", "Land"),
    ], [new("1", "Privat"), new("2", "Geschäftlich"), new("3", "Sonstige")], "1");

    public static readonly Feldart Ereignis = new(Mimetypen.Ereignis, "Datum", [new("data1", "", Teilfeldformat.Datum)],
        [new("3", "Geburtstag"), new("1", "Jahrestag"), new("2", "Sonstiges")], "3");

    public static readonly Feldart Organisation = new(Mimetypen.Organisation, "Firma",
        [new("data1", "Firma"), new("data4", "Position"), new("data5", "Abteilung")], [], "1");

    public static readonly Feldart Webseite = new(Mimetypen.Webseite, "Webseite", [new("data1", "")], [], "7");

    public static readonly Feldart Beziehung = new(Mimetypen.Beziehung, "Beziehung", [new("data1", "")],
    [
        new("14", "Ehepartner"), new("10", "Partner"), new("4", "Lebenspartner"), new("3", "Kind"), new("9", "Elternteil"),
        new("8", "Mutter"), new("5", "Vater"), new("2", "Bruder"), new("13", "Schwester"), new("12", "Verwandt"),
        new("6", "Freund"), new("1", "Assistent"), new("7", "Vorgesetzt"), new("11", "Empfohlen von"),
    ], "14");

    public static readonly Feldart Spitzname = new(Mimetypen.Spitzname, "Spitzname", [new("data1", "")], [], null);

    public static readonly Feldart Notiz = new(Mimetypen.Notiz, "Notiz", [new("data1", "", Teilfeldformat.Mehrzeilig)], [], null);

    /// <summary>In der Reihenfolge, in der der Editor sie anzeigt und zum Hinzufügen anbietet.</summary>
    public static readonly IReadOnlyList<Feldart> Alle =
        [Telefon, Email, Adresse, Ereignis, Organisation, Webseite, Beziehung, Spitzname, Notiz];

    public static Feldart? Zu(string mimetyp) => Alle.FirstOrDefault(a => a.Mimetyp == mimetyp);

    /// <summary>Typ einer Angabe zur Anzeige; eigene Bezeichnungen (Typ 0) erscheinen mit ihrem Text.</summary>
    public static Angabentyp? TypVon(Feldart art, ArbeitsDatenzeile zeile)
    {
        if (!art.HatTypen) return null;
        var wert = zeile.Wert("data2");
        if (wert == Eigene) return new Angabentyp(Eigene, zeile.Wert("data3") is { Length: > 0 } eigen ? eigen : "Eigene");
        return art.Typen.FirstOrDefault(t => t.Wert == wert);
    }

    /// <summary>Typen zur Auswahl; eine vorhandene eigene Bezeichnung bleibt wählbar.</summary>
    public static IReadOnlyList<Angabentyp> TypenFuer(Feldart art, ArbeitsDatenzeile zeile) =>
        TypVon(art, zeile) is { Wert: Eigene } eigen ? [eigen, .. art.Typen] : art.Typen;

    public static void TypSetzen(ArbeitsDatenzeile zeile, Angabentyp typ)
    {
        zeile.Werte["data2"] = typ.Wert;
        if (typ.Wert != Eigene) zeile.Werte["data3"] = null;
    }

    public static ArbeitsDatenzeile NeueZeile(Feldart art)
    {
        var werte = new Dictionary<string, string?>();
        if (art.Standardtyp is { } typ) werte["data2"] = typ;
        return new ArbeitsDatenzeile(0, art.Mimetyp, werte, false);
    }

    /// <summary>Wert einer Spalte zur Anzeige.</summary>
    public static string Lesen(ArbeitsDatenzeile zeile, Teilfeld feld)
    {
        var wert = zeile.Wert(feld.Spalte) ?? "";
        return feld.Format == Teilfeldformat.Datum ? Datum.ZurAnzeige(wert) : wert;
    }

    /// <summary>
    /// Schreibt eine Eingabe; false, wenn sie nicht passt (etwa ein unmögliches Datum). Bei Adressen wird die
    /// zusammengesetzte Anschrift in data1 neu gebildet, damit Handy und Suche sie wie eingegeben zeigen.
    /// </summary>
    public static bool Schreiben(ArbeitsDatenzeile zeile, Teilfeld feld, string eingabe)
    {
        var text = string.IsNullOrWhiteSpace(eingabe) ? null : feld.Format == Teilfeldformat.Mehrzeilig ? eingabe.TrimEnd() : eingabe.Trim();
        if (feld.Format == Teilfeldformat.Datum && text is not null)
        {
            if (Datum.AusAnzeige(text) is not { } gespeichert) return false;
            text = gespeichert;
        }
        zeile.Werte[feld.Spalte] = text;
        if (zeile.Mimetyp == Mimetypen.Adresse) zeile.Werte["data1"] = AnschriftBilden(zeile);
        return true;
    }

    /// <summary>Anschrift in deutscher Reihenfolge: Straße, PLZ und Ort, Region, Land.</summary>
    public static string? AnschriftBilden(ArbeitsDatenzeile zeile)
    {
        string? W(string spalte) => zeile.Wert(spalte)?.Trim() is { Length: > 0 } t ? t : null;
        var ort = string.Join(' ', new[] { W("data9"), W("data7") }.OfType<string>());
        var teile = new[] { W("data4"), ort.Length > 0 ? ort : null, W("data8"), W("data10") }.OfType<string>().ToList();
        return teile.Count == 0 ? null : string.Join('\n', teile);
    }
}

/// <summary>Datumsangaben wie bei Android: JJJJ-MM-TT oder ohne Jahr --MM-TT.</summary>
public static class Datum
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    public static string ZurAnzeige(string gespeichert)
    {
        if (DateOnly.TryParseExact(gespeichert, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var mitJahr))
            return mitJahr.ToString("dd.MM.yyyy", Deutsch);
        if (gespeichert.Length == 7 && gespeichert.StartsWith("--", StringComparison.Ordinal)
            && DateOnly.TryParseExact("2000" + gespeichert[1..], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var ohneJahr))
            return ohneJahr.ToString("dd.MM.", Deutsch);
        // Andere Schreibweisen anderer Apps unverändert zeigen.
        return gespeichert;
    }

    /// <summary>TT.MM.JJJJ, T.M.JJJJ oder TT.MM. ohne Jahr; null bei unmöglichen Daten.</summary>
    public static string? AusAnzeige(string eingabe)
    {
        var text = eingabe.Trim();
        if (DateOnly.TryParseExact(text, ["d.M.yyyy", "dd.MM.yyyy"], Deutsch, DateTimeStyles.None, out var mitJahr))
            return mitJahr.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        // Ohne Jahr gegen ein Schaltjahr prüfen, damit der 29.02. gültig bleibt.
        if (DateOnly.TryParseExact("2000." + text.TrimEnd('.'), ["yyyy.d.M", "yyyy.dd.MM"], Deutsch, DateTimeStyles.None, out var ohneJahr))
            return ohneJahr.ToString("--MM-dd", CultureInfo.InvariantCulture);
        // Bereits gespeicherte Form unverändert übernehmen.
        return DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? text : null;
    }
}
