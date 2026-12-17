using PhoneNumbers;

namespace Kontaktkur.Core.Kontakte;

/// <summary>Vergleichbare Form von Telefonnummern: E.164, wenn libphonenumber die Nummer versteht, sonst nur die Ziffern.</summary>
public sealed class Telefonnummern(string region = "DE")
{
    private static readonly PhoneNumberUtil Werkzeug = PhoneNumberUtil.GetInstance();

    public string Region { get; } = region;

    public string Vergleichsform(string? nummer)
    {
        if (string.IsNullOrWhiteSpace(nummer)) return "";
        try
        {
            var gelesen = Werkzeug.Parse(nummer, Region);
            if (Werkzeug.IsPossibleNumber(gelesen)) return Werkzeug.Format(gelesen, PhoneNumberFormat.E164);
        }
        catch (NumberParseException)
        {
            // Keine Telefonnummer im engeren Sinn, etwa Kurzwahl oder Text: unten auf Ziffern zurückfallen.
        }
        return new string([.. nummer.Where(char.IsAsciiDigit)]);
    }

    /// <summary>Internationale Schreibweise für die Anzeige und für „Nummern vereinheitlichen“; unverändert, wenn unbekannt.</summary>
    public string International(string nummer)
    {
        try
        {
            var gelesen = Werkzeug.Parse(nummer, Region);
            if (Werkzeug.IsValidNumber(gelesen)) return Werkzeug.Format(gelesen, PhoneNumberFormat.INTERNATIONAL);
        }
        catch (NumberParseException)
        {
        }
        return nummer;
    }
}
