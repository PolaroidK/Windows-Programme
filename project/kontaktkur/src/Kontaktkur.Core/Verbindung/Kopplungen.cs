using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kontaktkur.Core.Protokoll;

namespace Kontaktkur.Core.Verbindung;

/// <summary>Ein gekoppeltes Gerät. Vom Token wird nur der SHA-256 gespeichert.</summary>
public sealed record GekoppeltesGeraet(string GeraeteId, string Name, string TokenHash, DateTimeOffset Gekoppelt, DateTimeOffset ZuletztGesehen);

/// <summary>
/// Verwaltet Kopplungscodes und gekoppelte Geräte. Ein Code ist 128 Bit Zufall, einmal verwendbar und verfällt nach
/// fünf Minuten. Gespeichert wird in kopplungen.json im Datenordner.
/// </summary>
public sealed class Kopplungen
{
    public static readonly TimeSpan CodeGueltigkeit = TimeSpan.FromMinutes(5);

    private readonly Datenordner _ordner;
    private readonly TimeProvider _uhr;
    private readonly Lock _sperre = new();
    private List<GekoppeltesGeraet> _geraete;
    private (string Code, DateTimeOffset Ablauf)? _offenerCode;

    public Kopplungen(Datenordner ordner, TimeProvider? uhr = null)
    {
        _ordner = ordner;
        _uhr = uhr ?? TimeProvider.System;
        _geraete = Laden();
    }

    public IReadOnlyList<GekoppeltesGeraet> Geraete
    {
        get { lock (_sperre) return [.. _geraete]; }
    }

    /// <summary>Erzeugt einen neuen Kopplungscode; ein vorheriger offener Code verfällt damit.</summary>
    public string CodeErzeugen()
    {
        lock (_sperre)
        {
            var code = Base64Url.Zufall(16);
            _offenerCode = (code, _uhr.GetUtcNow() + CodeGueltigkeit);
            return code;
        }
    }

    /// <summary>Verwirft den offenen Code, etwa beim Schließen des Kopplungsdialogs.</summary>
    public void CodeVerwerfen()
    {
        lock (_sperre) _offenerCode = null;
    }

    /// <summary>Prüft den Code, verbraucht ihn und koppelt das Gerät. Gibt Geräte-ID und Token zurück oder null.</summary>
    public (string GeraeteId, string Token)? Koppeln(string code, string geraeteName)
    {
        lock (_sperre)
        {
            if (_offenerCode is not { } offen) return null;
            var passt = CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(code), Encoding.ASCII.GetBytes(offen.Code));
            if (!passt || _uhr.GetUtcNow() > offen.Ablauf) return null;
            _offenerCode = null;
            var geraeteId = Base64Url.Zufall(16);
            var token = Base64Url.Zufall(32);
            var jetzt = _uhr.GetUtcNow();
            _geraete.Add(new GekoppeltesGeraet(geraeteId, Kuerzen(geraeteName), Hash(token), jetzt, jetzt));
            Speichern();
            return (geraeteId, token);
        }
    }

    /// <summary>Prüft Geräte-ID und Token einer Wiederverbindung.</summary>
    public GekoppeltesGeraet? Anmelden(string geraeteId, string token, string geraeteName)
    {
        lock (_sperre)
        {
            var index = _geraete.FindIndex(g => g.GeraeteId == geraeteId);
            if (index < 0) return null;
            var geraet = _geraete[index];
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(token)), Encoding.ASCII.GetBytes(geraet.TokenHash)))
                return null;
            geraet = geraet with { Name = Kuerzen(geraeteName), ZuletztGesehen = _uhr.GetUtcNow() };
            _geraete[index] = geraet;
            Speichern();
            return geraet;
        }
    }

    public void Entfernen(string geraeteId)
    {
        lock (_sperre)
        {
            if (_geraete.RemoveAll(g => g.GeraeteId == geraeteId) > 0) Speichern();
        }
    }

    private static string Hash(string token) => Base64Url.Kodieren(SHA256.HashData(Encoding.ASCII.GetBytes(token)));

    private static string Kuerzen(string name) => name.Length <= 128 ? name : name[..128];

    private List<GekoppeltesGeraet> Laden()
    {
        if (!File.Exists(_ordner.Kopplungen)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<GekoppeltesGeraet>>(File.ReadAllBytes(_ordner.Kopplungen), ProtokollJson.Optionen) ?? [];
        }
        catch (JsonException)
        {
            // Beschädigte Datei: ohne Kopplungen weiterarbeiten; Geräte koppeln sich neu, die Datei wird beim nächsten Speichern ersetzt.
            return [];
        }
    }

    private void Speichern() =>
        Datenordner.AtomarSchreiben(_ordner.Kopplungen, JsonSerializer.SerializeToUtf8Bytes(_geraete, ProtokollJson.Optionen));
}
