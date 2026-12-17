using Kontaktkur.Core.Kontakte;
using Kontaktkur.Core.Protokoll;

namespace Kontaktkur.Tests.Hilfen;

/// <summary>
/// Künstlicher Kontaktbestand nach dem typischen Bild: Personen im Google-Konto, Kopien im Gerät und im
/// Samsung-Konto, eine Dublette mit anders geschriebener Nummer und ein nicht beschreibbarer WhatsApp-Eintrag.
/// </summary>
public static class Beispielkontakte
{
    public static readonly KontoSchluessel Google = new("com.google", "erika@example.com");
    public static readonly KontoSchluessel Geraet = new("vnd.sec.contact.phone", "vnd.sec.contact.phone");
    public static readonly KontoSchluessel Samsung = new("com.samsung.android.coreapps", "erika@example.com");
    public static readonly KontoSchluessel WhatsApp = new("com.whatsapp", "WhatsApp");

    public static IReadOnlyList<Konto> Konten() =>
    [
        new(Google.Typ, Google.Name, "Google", true),
        new(Geraet.Typ, Geraet.Name, "Gerät", true),
        new(Samsung.Typ, Samsung.Name, "Samsung-Konto", true),
        new(WhatsApp.Typ, WhatsApp.Name, "WhatsApp", false),
    ];

    /// <summary>Gruppen: bei Google „Meine Kontakte“ und „Familie“, im Gerät ebenfalls „Familie“.</summary>
    public static IReadOnlyList<Gruppe> Gruppen() =>
    [
        new(1, Google.Typ, Google.Name, "System Group: My Contacts", "Contacts"),
        new(2, Google.Typ, Google.Name, "Familie", null),
        new(3, Google.Typ, Google.Name, "Starred in Android", "Starred"),
        new(4, Geraet.Typ, Geraet.Name, "Familie", null),
    ];

    /// <summary>Rohkontakte mit fortlaufenden Kennungen; Datenzeilen erhalten Kennungen ab 1000.</summary>
    public static List<Rohkontakt> Rohkontakte()
    {
        var datenId = 1000L;
        Datenzeile Zeile(string mimetyp, params (string Spalte, string Wert)[] werte) =>
            new(datenId++, mimetyp, werte.ToDictionary(w => w.Spalte, w => (string?)w.Wert), false);
        Datenzeile Name(string vor, string nach) => Zeile(Mimetypen.Name, ("data1", $"{vor} {nach}".Trim()), ("data2", vor), ("data3", nach));
        Datenzeile Tel(string nummer) => Zeile(Mimetypen.Telefon, ("data1", nummer), ("data2", "2"));
        Datenzeile Mail(string adresse) => Zeile(Mimetypen.Email, ("data1", adresse), ("data2", "1"));

        return
        [
            // Anna: Google und eine Kopie im Gerät mit zusätzlicher Notiz.
            new(1, 1, Google.Typ, Google.Name, 3, false, false, [Name("Anna", "Beispiel"), Tel("+49 30 1234567")]),
            new(2, 1, Geraet.Typ, Geraet.Name, 1, false, true, [Name("Anna", "Beispiel"), Tel("030 1234567"), Zeile(Mimetypen.Notiz, ("data1", "Kollegin"))]),
            // Bernd: nur im Gerät, Favorit, in der Gruppe „Familie“ des Geräts.
            new(3, 2, Geraet.Typ, Geraet.Name, 2, true, false,
                [Name("Bernd", "Muster"), Tel("0171 5550101"), Mail("bernd@example.org"), Zeile(Mimetypen.Gruppe, ("data1", "4"))]),
            // Clara: Google, dazu WhatsApp (nicht beschreibbar).
            new(4, 3, Google.Typ, Google.Name, 5, false, false, [Name("Clara", "Probe"), Tel("+49 171 5550202")]),
            new(5, 3, WhatsApp.Typ, WhatsApp.Name, 1, false, false, [Zeile("vnd.android.cursor.item/vnd.com.whatsapp.profile", ("data1", "4917155502020@s.whatsapp.net"))]),
            // Dieter zweimal als getrennte Personen: Samsung-Konto und Google mit anders geschriebener Nummer.
            new(6, 4, Samsung.Typ, Samsung.Name, 1, false, false, [Name("Dieter", "Test"), Tel("0049 160 5550303")]),
            new(7, 5, Google.Typ, Google.Name, 2, false, false, [Name("Dieter", ""), Tel("+491605550303"), Mail("dieter@example.net")]),
        ];
    }

    public static KontakteAntwort Stand(string id = "1") => new(id, Konten(), Gruppen(), Rohkontakte());

    /// <summary>Größerer künstlicher Bestand für die Vorschau: die Grundfälle und weitere erfundene Personen.</summary>
    public static List<Rohkontakt> Vorschau()
    {
        var liste = Rohkontakte();
        var weitere = new (string Vor, string Nach, string Nummer, KontoSchluessel Konto)[]
        {
            ("Emil", "Fiktiv", "0152 5550404", Geraet),
            ("Frieda", "Erfunden", "+49 89 5550505", Google),
            ("Gustav", "Platzhalter", "0176 5550606", Samsung),
            ("Hanna", "Muster", "+49 40 5550707", Google),
            ("Ida", "Probe", "0160 5550808", Geraet),
            ("Jonas", "Beispiel", "+49 151 5550909", Google),
            ("Karla", "Vorlage", "0221 5551010", Geraet),
            ("Lukas", "Test", "+49 711 5551111", Google),
        };
        var id = 100L;
        var datenId = 5000L;
        foreach (var (vor, nach, nummer, konto) in weitere)
        {
            liste.Add(new Rohkontakt(id, id, konto.Typ, konto.Name, 1, false, false,
            [
                new Datenzeile(datenId++, Mimetypen.Name, new Dictionary<string, string?> { ["data1"] = $"{vor} {nach}", ["data2"] = vor, ["data3"] = nach }, false),
                new Datenzeile(datenId++, Mimetypen.Telefon, new Dictionary<string, string?> { ["data1"] = nummer, ["data2"] = "2" }, false),
            ]));
            id++;
        }
        return liste;
    }
}
