using System.Windows.Input;
using Kontaktkur.Core.Kontakte;
using Kontaktkur.Core.Sicherung;

namespace Kontaktkur.ViewModels;

/// <summary>Auswahl eines Kontos; ohne Schlüssel steht sie für „alle Konten“.</summary>
public sealed record KontoAuswahl(KontoSchluessel? Schluessel, string Anzeige)
{
    public override string ToString() => Anzeige;
}

/// <summary>Eine Zeile der Kontaktliste.</summary>
public sealed class PersonZeile(Person person, Func<KontoSchluessel, string> kontoText)
{
    public Person Person { get; } = person;

    public long Id => Person.Id;

    public string Name => Person.Anzeigename;

    /// <summary>Bis zu zwei Anfangsbuchstaben für den Avatar, sonst eine Raute für Einträge ohne Namen.</summary>
    public string Initialen
    {
        get
        {
            var buchstaben = Name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.FirstOrDefault(char.IsLetter)).Where(char.IsLetter).ToList();
            if (buchstaben.Count == 0) return "#";
            return string.Concat(buchstaben.Count == 1 ? [buchstaben[0]] : new[] { buchstaben[0], buchstaben[^1] }).ToUpperInvariant();
        }
    }

    public string Nummern => string.Join(", ", Person.Telefonnummern);

    public string Emails => string.Join(", ", Person.Emails);

    /// <summary>Zweite Zeile der Liste: Nummern, sonst Mailadressen.</summary>
    public string Untertitel => Nummern.Length > 0 ? Nummern : Emails;

    public string Konten => string.Join(" · ", Person.Konten.Select(kontoText));

    public int Kopien => Person.Rohkontakte.Count;

    public bool MehrereEintraege => Kopien > 1;

    public bool Favorit => Person.Rohkontakte.Any(r => r.Favorit);
}

/// <summary>Ein Eintrag einer Dublette im Vergleich.</summary>
public sealed record DublettenEintrag(string Konto, string Name, string Nummern, string Emails);

/// <summary>Eine vermutete Dublette mit Vergleich der Einträge, Vorschau des Ergebnisses und wählbarem Zielkonto.</summary>
public sealed class DublettenZeile(
    Dublette dublette, IReadOnlyList<KontoAuswahl> zielkonten, ICommand zusammenfuehren, Func<KontoSchluessel, string> kontoText, Telefonnummern nummern)
    : Beobachtbar
{
    private KontoAuswahl? _ziel = zielkonten.FirstOrDefault();

    public Dublette Dublette { get; } = dublette;

    public string Namen => string.Join("  ·  ", Dublette.Personen.Select(p => p.Anzeigename).Distinct());

    public string Gruende => string.Join(" · ", Dublette.Gruende);

    public IReadOnlyList<DublettenEintrag> Eintraege { get; } = [.. dublette.Personen.SelectMany(p => p.Rohkontakte).Select(r =>
    {
        var person = new Person(r.PersonId, [r]);
        return new DublettenEintrag(kontoText(r.Konto), person.Anzeigename, string.Join(", ", person.Telefonnummern), string.Join(", ", person.Emails));
    })];

    /// <summary>Was nach dem Zusammenführen übrig bleibt: ein Name und die verschiedenen Nummern und Mailadressen.</summary>
    public string Ergebnis
    {
        get
        {
            var alle = new Person(0, [.. Dublette.Personen.SelectMany(p => p.Rohkontakte)]);
            var nummernAnzahl = alle.Telefonnummern.Select(nummern.Vergleichsform).Distinct().Count();
            return $"{alle.Anzeigename} · {Core.Anzahl.Text(nummernAnzahl, "Nummer", "Nummern")} · {Core.Anzahl.Text(alle.Emails.Count, "E-Mail", "E-Mails")}";
        }
    }

    public IReadOnlyList<KontoAuswahl> Zielkonten { get; } = zielkonten;

    public KontoAuswahl? Ziel
    {
        get => _ziel;
        set => Setzen(ref _ziel, value);
    }

    public ICommand Zusammenfuehren { get; } = zusammenfuehren;
}

/// <summary>Eine Sicherung in der Liste.</summary>
public sealed record SicherungsZeile(Sicherungsdatei Datei)
{
    public string Zeitpunkt => Datei.Zeitpunkt.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", System.Globalization.CultureInfo.GetCultureInfo("de-DE"));

    public string Geraet => Datei.Geraet;

    public int Rohkontakte => Datei.Rohkontakte;
}

/// <summary>Anzahl der Einträge je Konto für die Umzugsübersicht.</summary>
public sealed record KontoZaehlung(string Konto, int Eintraege, bool Beschreibbar)
{
    public string Hinweis => Beschreibbar ? "" : "Nur lesen";

    public string EintraegeText => Core.Anzahl.Text(Eintraege, "Eintrag", "Einträge");
}
