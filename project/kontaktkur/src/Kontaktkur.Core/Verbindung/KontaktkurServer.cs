using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Kontaktkur.Core.Protokoll;

namespace Kontaktkur.Core.Verbindung;

/// <summary>
/// Lauscht im lokalen Netz auf die App (TLS 1.3, selbst ausgestelltes Zertifikat), führt hallo und Kopplung
/// beziehungsweise Anmeldung durch und meldet jede angemeldete <see cref="Sitzung"/>. Es gibt höchstens eine aktive
/// Sitzung; eine neue Anmeldung löst die vorherige ab.
/// </summary>
public sealed class KontaktkurServer : IAsyncDisposable
{
    public const int StandardPort = 48623;
    public static readonly TimeSpan HandshakeFrist = TimeSpan.FromSeconds(30);

    private readonly X509Certificate2 _zertifikat;
    private readonly Kopplungen _kopplungen;
    private readonly string _rechner;
    private readonly string _programm;
    private readonly TimeProvider _uhr;
    private readonly CancellationTokenSource _ende = new();
    private TcpListener? _lauscher;
    private Task? _annehmen;
    private Sitzung? _aktiv;

    public KontaktkurServer(X509Certificate2 zertifikat, Kopplungen kopplungen, string rechner, string programm, TimeProvider? uhr = null)
    {
        _zertifikat = zertifikat;
        _kopplungen = kopplungen;
        _rechner = rechner;
        _programm = programm;
        _uhr = uhr ?? TimeProvider.System;
    }

    /// <summary>Tatsächlich belegter Port nach <see cref="Starten"/>.</summary>
    public int Port { get; private set; }

    public Sitzung? AktiveSitzung => Volatile.Read(ref _aktiv);

    /// <summary>Neue angemeldete Sitzung; neu gekoppelt ist true bei einer frischen Kopplung.</summary>
    public event Action<Sitzung, bool>? SitzungGeoeffnet;

    /// <summary>Abgelehnter Verbindungsversuch mit Grund für Menschen, etwa falscher Kopplungscode.</summary>
    public event Action<string>? VerbindungAbgelehnt;

    public void Starten(IPAddress adresse, int port)
    {
        _lauscher = new TcpListener(adresse, port);
        _lauscher.Start();
        Port = ((IPEndPoint)_lauscher.LocalEndpoint).Port;
        _annehmen = Task.Run(AnnehmenAsync);
    }

    private async Task AnnehmenAsync()
    {
        while (!_ende.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _lauscher!.AcceptTcpClientAsync(_ende.Token).ConfigureAwait(false);
            }
            catch (Exception fehler) when (fehler is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }
            _ = Task.Run(() => VerbindungAufbauenAsync(client));
        }
    }

    private async Task VerbindungAufbauenAsync(TcpClient client)
    {
        client.NoDelay = true;
        var tls = new SslStream(client.GetStream(), leaveInnerStreamOpen: false);
        var uebergeben = false;
        try
        {
            using var frist = CancellationTokenSource.CreateLinkedTokenSource(_ende.Token);
            frist.CancelAfter(HandshakeFrist);
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
            {
                ServerCertificate = _zertifikat,
                EnabledSslProtocols = SslProtocols.Tls13,
                ClientCertificateRequired = false,
            }, frist.Token).ConfigureAwait(false);

            var hallo = await Rahmen.LesenAsync(tls, frist.Token).ConfigureAwait(false);
            if (hallo is not Hallo gegenHallo)
            {
                await AblehnenAsync(tls, FehlerCode.UngueltigeNachricht, "Zuerst hallo senden.", frist.Token).ConfigureAwait(false);
                return;
            }
            await Rahmen.SchreibenAsync(tls, new Hallo(ProtokollJson.Version, ProtokollJson.AeltesteGegenversion, _programm), frist.Token).ConfigureAwait(false);
            if (gegenHallo.Protokoll < ProtokollJson.AeltesteGegenversion)
            {
                await AblehnenAsync(tls, FehlerCode.Protokollversion, "Die App ist zu alt für dieses Programm. Bitte Kontaktkur auf dem Handy aktualisieren.", frist.Token).ConfigureAwait(false);
                return;
            }
            if (gegenHallo.AeltesteGegenversion > ProtokollJson.Version)
            {
                await AblehnenAsync(tls, FehlerCode.Protokollversion, "Das Programm ist zu alt für diese App. Bitte Kontaktkur auf dem PC aktualisieren.", frist.Token).ConfigureAwait(false);
                return;
            }

            var anmeldung = await Rahmen.LesenAsync(tls, frist.Token).ConfigureAwait(false);
            Sitzung? sitzung;
            var neu = false;
            switch (anmeldung)
            {
                case Koppeln koppeln:
                    if (_kopplungen.Koppeln(koppeln.Code, koppeln.Geraet.Name) is not { } gekoppelt)
                    {
                        await AblehnenAsync(tls, FehlerCode.UngueltigerCode, "Der Kopplungscode ist falsch, schon verwendet oder abgelaufen. Bitte am PC einen neuen QR-Code anzeigen lassen.", frist.Token).ConfigureAwait(false);
                        return;
                    }
                    await Rahmen.SchreibenAsync(tls, new Gekoppelt(gekoppelt.GeraeteId, gekoppelt.Token, _rechner), frist.Token).ConfigureAwait(false);
                    sitzung = new Sitzung(tls, client, gekoppelt.GeraeteId, koppeln.Geraet.Name, _uhr);
                    neu = true;
                    break;
                case Anmelden anmelden:
                    if (_kopplungen.Anmelden(anmelden.GeraeteId, anmelden.Token, anmelden.Geraet.Name) is not { } geraet)
                    {
                        await AblehnenAsync(tls, FehlerCode.NichtGekoppelt, "Dieses Handy ist mit dem PC nicht (mehr) gekoppelt. Bitte neu koppeln.", frist.Token).ConfigureAwait(false);
                        return;
                    }
                    await Rahmen.SchreibenAsync(tls, new Angemeldet(_rechner), frist.Token).ConfigureAwait(false);
                    sitzung = new Sitzung(tls, client, geraet.GeraeteId, geraet.Name, _uhr);
                    break;
                default:
                    await AblehnenAsync(tls, FehlerCode.NichtAngemeldet, "Vor Anfragen koppeln oder anmelden.", frist.Token).ConfigureAwait(false);
                    return;
            }

            uebergeben = true;
            var vorher = Interlocked.Exchange(ref _aktiv, sitzung);
            sitzung.Getrennt += (s, _) => Interlocked.CompareExchange(ref _aktiv, null, s);
            sitzung.Starten();
            if (vorher is not null) await vorher.DisposeAsync().ConfigureAwait(false);
            SitzungGeoeffnet?.Invoke(sitzung, neu);
        }
        catch (Exception fehler) when (fehler is IOException or AuthenticationException or OperationCanceledException or UngueltigeNachrichtException or ObjectDisposedException)
        {
            VerbindungAbgelehnt?.Invoke(fehler is AuthenticationException
                ? "Ein Gerät hat die verschlüsselte Verbindung abgelehnt."
                : "Ein Verbindungsversuch wurde vor der Anmeldung abgebrochen.");
        }
        finally
        {
            if (!uebergeben)
            {
                await tls.DisposeAsync().ConfigureAwait(false);
                client.Dispose();
            }
        }
    }

    private async Task AblehnenAsync(SslStream tls, FehlerCode code, string meldung, CancellationToken abbruch)
    {
        VerbindungAbgelehnt?.Invoke(meldung);
        try { await Rahmen.SchreibenAsync(tls, new Fehler(code, meldung), abbruch).ConfigureAwait(false); }
        catch (Exception fehler) when (fehler is IOException or OperationCanceledException) { }
    }

    public async ValueTask DisposeAsync()
    {
        _ende.Cancel();
        _lauscher?.Stop();
        if (_annehmen is not null) await _annehmen.ConfigureAwait(false);
        if (Interlocked.Exchange(ref _aktiv, null) is { } sitzung) await sitzung.DisposeAsync().ConfigureAwait(false);
        _ende.Dispose();
    }
}
