using System.Windows.Input;
using Kontaktkur.Core.Kontakte;
using Kontaktkur.Core.Protokoll;
using Kontaktkur.Core.Sicherung;

namespace Kontaktkur.ViewModels;

/// <summary>Auswahl eines Kontos; ohne Schlüssel steht sie für „alle Konten“.</summary>
public sealed record KontoAuswahl(KontoSchluessel? Schluessel, string Anzeige)
{
    public override string ToString() => Anzeige;
}

/// <summary>Eine Zeile der Kontaktliste.</summary>
public sealed class PersonZeile(Person person, Func<KontoSchluessel, string> kontoText, Func<KontoSchluessel, string> kontoKurz, Telefonnummern telefon)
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

    /// <summary>Jede Nummer einmal, international geschrieben, auch wenn sie in mehreren Einträgen verschieden steht.</summary>
    public string Nummern => string.Join(", ", Person.Telefonnummern
        .DistinctBy(telefon.Vergleichsform).Select(telefon.International));

    /// <summary>Wonach die Suche greift: auch die Nummern so, wie sie gespeichert sind.</summary>
    public string Suchtext => string.Join(" ", [Name, Nummern, .. Person.Telefonnummern, Emails]);

    public string Emails => string.Join(", ", Person.Emails);

    /// <summary>Zweite Zeile der Liste: Nummern, sonst Mailadressen.</summary>
    public string Untertitel => Nummern.Length > 0 ? Nummern : Emails;

    public string Konten => string.Join(" · ", Person.Konten.Select(kontoKurz).Distinct());

    public string KontenAusfuehrlich => string.Join("\n", Person.Konten.Select(kontoText));

    public int Kopien => Person.Rohkontakte.Count;

    public bool MehrereEintraege => Kopien > 1;

    public bool Favorit => Person.Rohkontakte.Any(r => r.Favorit);

    /// <summary>Name für Bedienungshilfen, die einen Listeneintrag vorlesen.</summary>
    public override string ToString() => Name;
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

    public override string ToString() => Namen;
}

/// <summary>Eine Sicherung in der Liste.</summary>
public sealed record SicherungsZeile(Sicherungsdatei Datei)
{
    public string Zeitpunkt => Datei.Zeitpunkt.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", System.Globalization.CultureInfo.GetCultureInfo("de-DE"));

    public string Geraet => Datei.Geraet;

    public int Rohkontakte => Datei.Rohkontakte;

    public override string ToString() => $"Sicherung vom {Zeitpunkt}, {Geraet}";
}

/// <summary>Eine Gruppe im Bereich „Gruppen“: Name zum Umbenennen, Konto, Mitglieder und ob sie sich ändern lässt.</summary>
public sealed class GruppenZeile(Gruppe gruppe, string konto, int mitglieder, bool veraenderbar, string hinweis,
    Func<GruppenZeile, string, bool> umbenennen, ICommand loeschen) : Beobachtbar
{
    public Gruppe Gruppe { get; private set; } = gruppe;

    public string Name
    {
        get => Gruppenzuordnung.Anzeigename(Gruppe);
        set
        {
            if (value == Name) return;
            umbenennen(this, value);
            Melden();
        }
    }

    public string Konto { get; } = konto;

    public string MitgliederText { get; } = Core.Anzahl.Text(mitglieder, "Kontakt", "Kontakte");

    /// <summary>Eine veränderbare, schon auf dem Handy vorhandene Gruppe ohne Mitglieder; sie lässt sich gesammelt löschen.</summary>
    public bool LeerUndLoeschbar { get; } = mitglieder == 0 && veraenderbar && gruppe.Id > 0;

    public bool Veraenderbar { get; } = veraenderbar;

    public string Hinweis { get; } = hinweis;

    public ICommand Loeschen { get; } = loeschen;

    internal void Ersetzen(Gruppe neu) => Gruppe = neu;

    public override string ToString() => Name;
}

/// <summary>Anzahl der Einträge je Konto für die Umzugsübersicht.</summary>
public sealed record KontoZaehlung(string Konto, int Eintraege, bool Beschreibbar)
{
    public string Hinweis => Beschreibbar ? "" : "Nur lesen";

    public string EintraegeText => Core.Anzahl.Text(Eintraege, "Eintrag", "Einträge");
}
