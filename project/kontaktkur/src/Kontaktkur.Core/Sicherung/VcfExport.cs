using System.Text;
using Kontaktkur.Core.Kontakte;
using Kontaktkur.Core.Protokoll;

namespace Kontaktkur.Core.Sicherung;

/// <summary>vCard 3.0 je Rohkontakt (RFC 2426) mit CRLF, Zeilenfaltung nach 75 Byte und maskierten Sonderzeichen.</summary>
public static class VcfExport
{
    public static string Erzeugen(IEnumerable<Rohkontakt> rohkontakte, IReadOnlyList<Konto> konten, IReadOnlyList<Gruppe> gruppen)
    {
        var text = new StringBuilder();
        foreach (var roh in rohkontakte)
        {
            var konto = konten.FirstOrDefault(k => k.KontoTyp == roh.KontoTyp && k.KontoName == roh.KontoName);
            if (konto is { Beschreibbar: false }) continue;
            Zeile(text, "BEGIN:VCARD");
            Zeile(text, "VERSION:3.0");
            var name = roh.Daten.FirstOrDefault(d => d.Mimetyp == Mimetypen.Name);
            var anzeige = name is null ? "" : Wert(name, "data1") ?? "";
            Zeile(text, "FN:" + Maskieren(anzeige));
            Zeile(text, "N:" + string.Join(';', new[] { "data3", "data2", "data5", "data4", "data6" }.Select(s => Maskieren(name is null ? "" : Wert(name, s) ?? ""))));
            foreach (var d in roh.Daten)
            {
                var w = Wert(d, "data1");
                if (string.IsNullOrWhiteSpace(w)) continue;
                switch (d.Mimetyp)
                {
                    case Mimetypen.Telefon: Zeile(text, $"TEL;TYPE={TelefonTyp(Wert(d, "data2"))}:{Maskieren(w)}"); break;
                    case Mimetypen.Email: Zeile(text, "EMAIL;TYPE=INTERNET:" + Maskieren(w)); break;
                    case Mimetypen.Organisation:
                        Zeile(text, "ORG:" + Maskieren(w));
                        if (Wert(d, "data4") is { Length: > 0 } titel) Zeile(text, "TITLE:" + Maskieren(titel));
                        break;
                    case Mimetypen.Notiz: Zeile(text, "NOTE:" + Maskieren(w)); break;
                    case Mimetypen.Spitzname: Zeile(text, "NICKNAME:" + Maskieren(w)); break;
                    case Mimetypen.Webseite: Zeile(text, "URL:" + Maskieren(w)); break;
                    case Mimetypen.Adresse:
                        var teile = new[] { "data5", "data6", "data4", "data7", "data8", "data9", "data10" }.Select(s => Maskieren(Wert(d, s) ?? "")).ToList();
                        // Ohne Einzelteile steht die ganze Anschrift im Straßenfeld.
                        if (teile.All(t => t.Length == 0)) teile[2] = Maskieren(w);
                        Zeile(text, $"ADR;TYPE={AdressTyp(Wert(d, "data2"))}:" + string.Join(';', teile));
                        break;
                    case Mimetypen.Ereignis when Wert(d, "data2") == "3": Zeile(text, "BDAY:" + Maskieren(w)); break;
                }
            }
            var kategorien = roh.Daten.Where(d => d.Mimetyp == Mimetypen.Gruppe)
                .Select(d => gruppen.FirstOrDefault(g => g.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) == Wert(d, "data1")))
                .OfType<Gruppe>().Where(g => g.SystemId is null).Select(g => Maskieren(g.Titel)).ToList();
            if (kategorien.Count > 0) Zeile(text, "CATEGORIES:" + string.Join(',', kategorien));
            if (roh.Favorit) Zeile(text, "X-STARRED:1");
            Zeile(text, "END:VCARD");
        }
        return text.ToString();
    }

    private static string? Wert(Datenzeile zeile, string spalte) => zeile.Werte.GetValueOrDefault(spalte);

    private static string TelefonTyp(string? typ) => typ switch
    {
        "1" => "HOME",
        "2" => "CELL",
        "3" => "WORK",
        "4" => "WORK,FAX",
        "5" => "HOME,FAX",
        "6" => "PAGER",
        _ => "VOICE",
    };

    private static string AdressTyp(string? typ) => typ switch
    {
        "1" => "HOME",
        "2" => "WORK",
        _ => "OTHER",
    };

    internal static string Maskieren(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace(";", "\\;", StringComparison.Ordinal)
            .Replace(",", "\\,", StringComparison.Ordinal).Replace("\r\n", "\\n", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\n", StringComparison.Ordinal);

    /// <summary>Faltet nach höchstens 75 Byte UTF-8, ohne ein Zeichen zu teilen; Folgezeilen beginnen mit einem Leerzeichen.</summary>
    internal static void Zeile(StringBuilder ziel, string zeile)
    {
        var grenze = 75;
        var bytes = 0;
        foreach (var rune in zeile.EnumerateRunes())
        {
            var laenge = rune.Utf8SequenceLength;
            if (bytes + laenge > grenze)
            {
                ziel.Append("\r\n ");
                bytes = 1;
                grenze = 75;
            }
            ziel.Append(rune.ToString());
            bytes += laenge;
        }
        ziel.Append("\r\n");
    }
}
