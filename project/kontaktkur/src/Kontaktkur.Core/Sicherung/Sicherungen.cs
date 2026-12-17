using System.Globalization;
using System.Text;
using System.Text.Json;
using Kontaktkur.Core.Protokoll;

namespace Kontaktkur.Core.Sicherung;

/// <summary>Vollständiger gelesener Stand eines Geräts zu einem Zeitpunkt.</summary>
public sealed record Sicherungsstand(
    int Format, DateTimeOffset Zeitpunkt, string Geraet, IReadOnlyList<Konto> Konten, IReadOnlyList<Gruppe> Gruppen, IReadOnlyList<Rohkontakt> Rohkontakte);

/// <summary>Eine gespeicherte Sicherung im Sicherungsordner.</summary>
public sealed record Sicherungsdatei(string Pfad, DateTimeOffset Zeitpunkt, string Geraet, int Rohkontakte);

/// <summary>
/// Sicherungen im Ordner Sicherungen des Datenordners: je Sicherung eine JSON-Datei mit dem vollständigen Stand
/// (Grundlage der Wiederherstellung) und eine gleichnamige VCF-Datei zum Import in jede Kontakte-App.
/// </summary>
public sealed class Sicherungen(Datenordner ordner, TimeProvider? uhr = null)
{
    public const int Format = 1;

    private readonly TimeProvider _uhr = uhr ?? TimeProvider.System;

    /// <summary>Legt eine Sicherung an; wirft, wenn sie nicht vollständig geschrieben werden konnte.</summary>
    public Sicherungsdatei Anlegen(KontakteAntwort stand, string geraet)
    {
        var zeitpunkt = _uhr.GetLocalNow();
        var name = zeitpunkt.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
        var basis = Path.Combine(ordner.Sicherungen, name);
        for (var n = 2; File.Exists(basis + ".json"); n++) basis = Path.Combine(ordner.Sicherungen, $"{name}_{n}");

        var inhalt = new Sicherungsstand(Format, zeitpunkt, geraet, stand.Konten, stand.Gruppen, stand.Rohkontakte);
        var json = JsonSerializer.SerializeToUtf8Bytes(inhalt, ProtokollJson.Optionen);
        Datenordner.AtomarSchreiben(basis + ".vcf", Encoding.UTF8.GetBytes(VcfExport.Erzeugen(stand.Rohkontakte, stand.Konten, stand.Gruppen)));
        Datenordner.AtomarSchreiben(basis + ".json", json);
        // Gegenlesen: Eine Sicherung gilt erst als angelegt, wenn sie sich wieder vollständig lesen lässt.
        var geprueft = Laden(basis + ".json");
        if (geprueft.Rohkontakte.Count != stand.Rohkontakte.Count)
            throw new IOException("Die Sicherung ließ sich nicht vollständig zurücklesen.");
        return new Sicherungsdatei(basis + ".json", zeitpunkt, geraet, stand.Rohkontakte.Count);
    }

    public IReadOnlyList<Sicherungsdatei> Auflisten()
    {
        if (!Directory.Exists(ordner.Sicherungen)) return [];
        var liste = new List<Sicherungsdatei>();
        foreach (var pfad in Directory.EnumerateFiles(ordner.Sicherungen, "*.json"))
        {
            try
            {
                var stand = Laden(pfad);
                liste.Add(new Sicherungsdatei(pfad, stand.Zeitpunkt, stand.Geraet, stand.Rohkontakte.Count));
            }
            catch (Exception fehler) when (fehler is JsonException or IOException or UngueltigeNachrichtException)
            {
                // Unlesbare Dateien erscheinen nicht in der Liste; sie bleiben unverändert liegen.
            }
        }
        return [.. liste.OrderByDescending(s => s.Zeitpunkt)];
    }

    public static Sicherungsstand Laden(string pfad)
    {
        var stand = JsonSerializer.Deserialize<Sicherungsstand>(File.ReadAllBytes(pfad), ProtokollJson.Optionen)
            ?? throw new IOException("Leere Sicherung.");
        if (stand.Format > Format)
            throw new IOException("Diese Sicherung stammt aus einer neueren Kontaktkur-Version. Bitte Kontaktkur aktualisieren.");
        return stand;
    }
}
