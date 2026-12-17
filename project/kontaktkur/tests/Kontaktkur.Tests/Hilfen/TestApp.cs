using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using Kontaktkur.Core.Kontakte;
using Kontaktkur.Core.Protokoll;
using Kontaktkur.Core.Verbindung;

namespace Kontaktkur.Tests.Hilfen;

/// <summary>
/// Nachbildung der Android-App nach contracts/protokoll.json: prüft den Fingerabdruck, koppelt oder meldet sich an,
/// beantwortet Anfragen aus einem Kontaktbestand im Speicher und wendet Pakete ganz oder gar nicht an. Sie ist die
/// ausführbare Referenz für das Verhalten der echten App.
/// </summary>
public sealed class TestApp : IAsyncDisposable
{
    private readonly List<Rohkontakt> _bestand;
    private readonly IReadOnlyList<Konto> _konten;
    private readonly List<Gruppe> _gruppen = [.. Beispielkontakte.Gruppen()];
    private readonly CancellationTokenSource _ende = new();
    private TcpClient? _client;
    private SslStream? _tls;
    private Task? _schleife;
    private long _naechsteId = 10_000;

    public TestApp(IReadOnlyList<Konto> konten, IEnumerable<Rohkontakt> bestand)
    {
        _konten = konten;
        _bestand = [.. bestand];
    }

    public string? GeraeteId { get; private set; }

    public string? Token { get; private set; }

    public IReadOnlyList<Rohkontakt> Bestand
    {
        get { lock (_bestand) return [.. _bestand]; }
    }

    public IReadOnlyList<Gruppe> Gruppen
    {
        get { lock (_bestand) return [.. _gruppen]; }
    }

    /// <summary>Übernimmt die gespeicherte Kopplung einer anderen Instanz, wie die App nach einem Neustart.</summary>
    public void KopplungUebernehmen(TestApp vorher) => (GeraeteId, Token) = (vorher.GeraeteId, vorher.Token);

    /// <summary>Ändert einen Rohkontakt „auf dem Handy“, damit die Version steigt (für Konfliktprüfungen).</summary>
    public void AufDemHandyAendern(long rohkontaktId)
    {
        lock (_bestand)
        {
            var i = _bestand.FindIndex(r => r.Id == rohkontaktId);
            _bestand[i] = _bestand[i] with { Version = _bestand[i].Version + 1 };
        }
    }

    /// <summary>Verbindet sich, prüft den Fingerabdruck und koppelt mit Code oder meldet sich mit gespeichertem Token an.</summary>
    public async Task<Nachricht> VerbindenAsync(int port, string fingerabdruck, string? code = null, int protokoll = ProtokollJson.Version)
    {
        _client = new TcpClient();
        await _client.ConnectAsync("127.0.0.1", port);
        _tls = new SslStream(_client.GetStream(), false, (_, zertifikat, _, _) =>
            zertifikat is not null && Base64Url.Kodieren(SHA256.HashData(zertifikat.GetRawCertData())) == fingerabdruck);
        await _tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
        {
            TargetHost = "kontaktkur",
            EnabledSslProtocols = SslProtocols.Tls13,
        });
        var geraet = new Geraet("Testgerät", "1.0", "17");
        await Rahmen.SchreibenAsync(_tls, new Hallo(protokoll, 1, "Kontaktkur-Test"), _ende.Token);
        var hallo = await Rahmen.LesenAsync(_tls, _ende.Token) ?? throw new IOException("Der Server hat die Verbindung beendet.");
        if (hallo is not Hallo) return hallo;
        await Rahmen.SchreibenAsync(_tls, code is not null
            ? new Koppeln(code, geraet)
            : new Anmelden(GeraeteId!, Token!, geraet), _ende.Token);
        var weiter = await Rahmen.LesenAsync(_tls, _ende.Token) ?? throw new IOException("Der Server hat die Verbindung beendet.");
        switch (weiter)
        {
            case Gekoppelt gekoppelt:
                (GeraeteId, Token) = (gekoppelt.GeraeteId, gekoppelt.Token);
                _schleife = Task.Run(BedienenAsync);
                break;
            case Angemeldet:
                _schleife = Task.Run(BedienenAsync);
                break;
        }
        return weiter;
    }

    private async Task BedienenAsync()
    {
        try
        {
            while (await Rahmen.LesenAsync(_tls!, _ende.Token) is { } anfrage)
            {
                Nachricht antwort = anfrage switch
                {
                    KontakteLesen lesen => new KontakteAntwort(lesen.Id, _konten, Gruppen, Bestand),
                    AenderungenAnwenden anwenden => Anwenden(anwenden),
                    Ping ping => new Pong(ping.Id),
                    _ => new Fehler(FehlerCode.UngueltigeNachricht, "Unerwartet."),
                };
                await Rahmen.SchreibenAsync(_tls!, antwort, _ende.Token);
            }
        }
        catch (Exception fehler) when (fehler is IOException or OperationCanceledException or ObjectDisposedException)
        {
        }
    }

    private Nachricht Anwenden(AenderungenAnwenden anfrage)
    {
        // Grenzen des Vertrags wie in der echten App: höchstens 100 Änderungen und Gewicht 250 je Paket.
        if (anfrage.Aenderungen.Count > Aenderungsplan.HoechstePaketgroesse || anfrage.Aenderungen.Sum(Aenderungsplan.Gewicht) > Aenderungsplan.HoechstesPaketgewicht)
            return new Fehler(FehlerCode.UngueltigeNachricht, "Paket zu groß.", anfrage.Id);
        lock (_bestand)
        {
            bool Beschreibbar(string typ, string name) => _konten.Any(k => k.KontoTyp == typ && k.KontoName == name && k.Beschreibbar);
            var konflikte = new List<long>();
            foreach (var aenderung in anfrage.Aenderungen)
            {
                var (id, version) = aenderung switch
                {
                    RohkontaktAendern a => (a.RohkontaktId, a.ErwarteteVersion),
                    RohkontaktLoeschen l => (l.RohkontaktId, l.ErwarteteVersion),
                    _ => (0L, 0L),
                };
                if (id == 0) continue;
                var roh = _bestand.FirstOrDefault(r => r.Id == id);
                if (roh is null || roh.Version != version) konflikte.Add(id);
                else if (!Beschreibbar(roh.KontoTyp, roh.KontoName))
                    return new Fehler(FehlerCode.KontoNichtBeschreibbar, "Konto nicht beschreibbar.", anfrage.Id);
            }
            if (anfrage.Aenderungen.OfType<RohkontaktAnlegen>().Any(a => !Beschreibbar(a.KontoTyp, a.KontoName)) ||
                anfrage.Aenderungen.OfType<GruppeAnlegen>().Any(a => !Beschreibbar(a.KontoTyp, a.KontoName)))
                return new Fehler(FehlerCode.KontoNichtBeschreibbar, "Konto nicht beschreibbar.", anfrage.Id);
            // Gruppen: fehlende sind Konflikte; Systemgruppen und Gruppen fremder Konten lehnt die App ab.
            var gruppenKonflikte = new List<long>();
            foreach (var gruppenId in anfrage.Aenderungen.Select(a => a switch { GruppeUmbenennen u => u.GruppeId, GruppeLoeschen l => l.GruppeId, _ => 0L }).Where(id => id > 0))
            {
                var gruppe = _gruppen.FirstOrDefault(g => g.Id == gruppenId);
                if (gruppe is null) gruppenKonflikte.Add(gruppenId);
                else if (gruppe.SystemId is not null || !Beschreibbar(gruppe.KontoTyp, gruppe.KontoName))
                    return new Fehler(FehlerCode.UngueltigeNachricht, "Gruppe nicht änderbar.", anfrage.Id);
            }
            if (anfrage.Aenderungen.Any(a => a is GruppeAnlegen { Titel: var t } && string.IsNullOrWhiteSpace(t) || a is GruppeUmbenennen { Titel: var u } && string.IsNullOrWhiteSpace(u)))
                return new Fehler(FehlerCode.UngueltigeNachricht, "Gruppe ohne Namen.", anfrage.Id);
            if (konflikte.Count > 0 || gruppenKonflikte.Count > 0)
                return new Ergebnis(anfrage.Id, ErgebnisStatus.Konflikt, Konflikte: konflikte, GruppenKonflikte: gruppenKonflikte.Count > 0 ? gruppenKonflikte : null);

            var neueIds = new Dictionary<string, long>();
            foreach (var aenderung in anfrage.Aenderungen)
            {
                switch (aenderung)
                {
                    case RohkontaktAnlegen a:
                        var neu = ++_naechsteId;
                        neueIds[a.Ref] = neu;
                        _bestand.Add(new Rohkontakt(neu, neu, a.KontoTyp, a.KontoName, 1, a.Favorit, a.FotoVon is not null,
                            [.. a.Daten.Select(d => new Datenzeile(++_naechsteId, d.Mimetyp, d.Werte, d.Primaer))]));
                        break;
                    case RohkontaktAendern a:
                        var i = _bestand.FindIndex(r => r.Id == a.RohkontaktId);
                        var daten = _bestand[i].Daten.Where(d => a.Entfernen?.Contains(d.Id) != true)
                            .Select(d => a.Setzen?.FirstOrDefault(s => s.DatenId == d.Id) is { } s
                                ? d with { Werte = Zusammen(d.Werte, s.Werte), Primaer = s.Primaer ?? d.Primaer } : d)
                            .Concat(a.Hinzufuegen?.Select(h => new Datenzeile(++_naechsteId, h.Mimetyp, h.Werte, h.Primaer)) ?? [])
                            .ToList();
                        _bestand[i] = _bestand[i] with
                        {
                            Version = _bestand[i].Version + 1,
                            Favorit = a.Favorit ?? _bestand[i].Favorit,
                            FotoVorhanden = _bestand[i].FotoVorhanden || a.FotoVon is not null,
                            Daten = daten,
                        };
                        break;
                    case RohkontaktLoeschen l:
                        _bestand.RemoveAll(r => r.Id == l.RohkontaktId);
                        break;
                    case GruppeAnlegen g:
                        var gruppenId = ++_naechsteId;
                        neueIds[g.Ref] = gruppenId;
                        _gruppen.Add(new Gruppe(gruppenId, g.KontoTyp, g.KontoName, g.Titel, null));
                        break;
                    case GruppeUmbenennen u:
                        var j = _gruppen.FindIndex(x => x.Id == u.GruppeId);
                        _gruppen[j] = _gruppen[j] with { Titel = u.Titel };
                        break;
                    case GruppeLoeschen gl:
                        // Wie der Android-Kontaktspeicher: Mitgliedschaften verschwinden mit der Gruppe.
                        _gruppen.RemoveAll(x => x.Id == gl.GruppeId);
                        var kennung = gl.GruppeId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        for (var k = 0; k < _bestand.Count; k++)
                        {
                            if (!_bestand[k].Daten.Any(d => d.Mimetyp == Mimetypen.Gruppe && d.Werte.GetValueOrDefault("data1") == kennung)) continue;
                            _bestand[k] = _bestand[k] with
                            {
                                Version = _bestand[k].Version + 1,
                                Daten = [.. _bestand[k].Daten.Where(d => !(d.Mimetyp == Mimetypen.Gruppe && d.Werte.GetValueOrDefault("data1") == kennung))],
                            };
                        }
                        break;
                }
            }
            return new Ergebnis(anfrage.Id, ErgebnisStatus.Angewendet, NeueIds: neueIds);
        }
    }

    private static Dictionary<string, string?> Zusammen(IReadOnlyDictionary<string, string?> alt, IReadOnlyDictionary<string, string?> neu)
    {
        var ergebnis = alt.ToDictionary(w => w.Key, w => w.Value);
        foreach (var (spalte, wert) in neu)
        {
            if (wert is null) ergebnis.Remove(spalte);
            else ergebnis[spalte] = wert;
        }
        return ergebnis;
    }

    public async ValueTask DisposeAsync()
    {
        await _ende.CancelAsync();
        _tls?.Dispose();
        _client?.Dispose();
        if (_schleife is not null) await _schleife;
        _ende.Dispose();
    }
}

internal static class RahmenErweiterung
{
    public static async Task<Nachricht?> LesenOderSendenAsync(this Stream strom, Nachricht senden, CancellationToken abbruch)
    {
        await Rahmen.SchreibenAsync(strom, senden, abbruch);
        return await Rahmen.LesenAsync(strom, abbruch);
    }
}
