namespace Kontaktkur.Core.Kontakte;

/// <summary>MIME-Typen von ContactsContract.CommonDataKinds und ihre Bedeutung für Kontaktkur.</summary>
public static class Mimetypen
{
    private const string Praefix = "vnd.android.cursor.item/";

    public const string Name = Praefix + "name";
    public const string Telefon = Praefix + "phone_v2";
    public const string Email = Praefix + "email_v2";
    public const string Adresse = Praefix + "postal-address_v2";
    public const string Organisation = Praefix + "organization";
    public const string Notiz = Praefix + "note";
    public const string Spitzname = Praefix + "nickname";
    public const string Webseite = Praefix + "website";
    public const string Ereignis = Praefix + "contact_event";
    public const string Beziehung = Praefix + "relation";
    public const string Messenger = Praefix + "im";
    public const string Sip = Praefix + "sip_address";
    public const string Foto = Praefix + "photo";
    public const string Gruppe = Praefix + "group_membership";

    /// <summary>
    /// Typen, die beim Zusammenführen und Umziehen in ein anderes Konto mitgenommen werden. Gruppen gehören zum Konto,
    /// Fotos übernimmt die App über fotoVon, und app-eigene Typen (etwa von WhatsApp) bleiben bei ihrer App.
    /// </summary>
    public static readonly IReadOnlySet<string> Uebertragbar = new HashSet<string>(StringComparer.Ordinal)
    {
        Name, Telefon, Email, Adresse, Organisation, Notiz, Spitzname, Webseite, Ereignis, Beziehung, Messenger, Sip,
    };

    public static string Anzeigename(string mimetyp) => mimetyp switch
    {
        Name => "Name",
        Telefon => "Telefon",
        Email => "E-Mail",
        Adresse => "Adresse",
        Organisation => "Firma",
        Notiz => "Notiz",
        Spitzname => "Spitzname",
        Webseite => "Webseite",
        Ereignis => "Datum",
        Beziehung => "Beziehung",
        Messenger => "Messenger",
        Sip => "SIP-Adresse",
        Foto => "Foto",
        Gruppe => "Gruppe",
        _ => mimetyp.StartsWith(Praefix, StringComparison.Ordinal) ? mimetyp[Praefix.Length..] : mimetyp,
    };
}
