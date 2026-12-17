using System.Collections.Concurrent;
using Kontaktkur.Core.Protokoll;

namespace Kontaktkur.Core.Verbindung;

/// <summary>Fehlermeldung der App zu einer Anfrage.</summary>
public sealed class AppFehlerException(FehlerCode code, string meldung) : Exception(meldung)
{
    public FehlerCode Code { get; } = code;
}

/// <summary>
/// Angemeldete Verbindung zu einer App. Ordnet Antworten über die Anfragekennung zu, beantwortet ping und schickt
/// nach 30 Sekunden Stille selbst ein ping; bleibt 90 Sekunden jede Nachricht aus, wird getrennt.
/// </summary>
public sealed class Sitzung : IAsyncDisposable, Kontakte.IKontaktGegenstelle
{
    public static readonly TimeSpan PingNach = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan TrennenNach = TimeSpan.FromSeconds(90);
    public static readonly TimeSpan AntwortFrist = TimeSpan.FromMinutes(3);

    private readonly Stream _strom;
    private readonly IDisposable? _verbindung;
    private readonly TimeProvider _uhr;
    private readonly SemaphoreSlim _schreiben = new(1, 1);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<Nachricht>> _offen = new();
    private readonly CancellationTokenSource _ende = new();
    private long _naechsteId;
    private long _zuletztEmpfangen;
    private long _zuletztGesendet;
    private Task? _lesen;
    private Task? _wachen;
    private int _getrennt;

    internal Sitzung(Stream strom, IDisposable? verbindung, string geraeteId, string geraeteName, TimeProvider uhr)
    {
        _strom = strom;
        _verbindung = verbindung;
        _uhr = uhr;
        GeraeteId = geraeteId;
        GeraeteName = geraeteName;
        _zuletztEmpfangen = _zuletztGesendet = uhr.GetTimestamp();
    }

    public string GeraeteId { get; }

    public string GeraeteName { get; }

    public bool Verbunden => Volatile.Read(ref _getrennt) == 0;

    /// <summary>Wird einmal ausgelöst, wenn die Verbindung endet; der Text nennt den Grund für Menschen.</summary>
    public event Action<Sitzung, string>? Getrennt;

    internal void Starten()
    {
        _lesen = Task.Run(LeseschleifeAsync);
        _wachen = Task.Run(WacheAsync);
    }

    public async Task<KontakteAntwort> KontakteLesenAsync(CancellationToken abbruch = default) =>
        await AnfrageAsync<KontakteAntwort>(id => new KontakteLesen(id), abbruch).ConfigureAwait(false);

    public async Task<Ergebnis> AenderungenAnwendenAsync(IReadOnlyList<Aenderung> aenderungen, CancellationToken abbruch = default) =>
        await AnfrageAsync<Ergebnis>(id => new AenderungenAnwenden(id, aenderungen), abbruch).ConfigureAwait(false);

    private async Task<T> AnfrageAsync<T>(Func<string, Nachricht> erzeugen, CancellationToken abbruch) where T : Nachricht
    {
        if (!Verbunden) throw new IOException("Die App ist nicht mehr verbunden.");
        var id = Interlocked.Increment(ref _naechsteId).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var warten = new TaskCompletionSource<Nachricht>(TaskCreationOptions.RunContinuationsAsynchronously);
        _offen[id] = warten;
        try
        {
            await SendenAsync(erzeugen(id), abbruch).ConfigureAwait(false);
            using var frist = CancellationTokenSource.CreateLinkedTokenSource(abbruch, _ende.Token);
            frist.CancelAfter(AntwortFrist);
            var antwort = await warten.Task.WaitAsync(frist.Token).ConfigureAwait(false);
            return antwort switch
            {
                T passend => passend,
                Fehler f => throw new AppFehlerException(f.Code, f.Meldung),
                _ => throw new UngueltigeNachrichtException($"Unerwartete Antwort {antwort.GetType().Name} auf Anfrage {id}."),
            };
        }
        catch (OperationCanceledException) when (!abbruch.IsCancellationRequested)
        {
            throw new TimeoutException("Die App hat nicht rechtzeitig geantwortet.");
        }
        finally
        {
            _offen.TryRemove(id, out _);
        }
    }

    private async Task SendenAsync(Nachricht nachricht, CancellationToken abbruch)
    {
        await _schreiben.WaitAsync(abbruch).ConfigureAwait(false);
        try
        {
            await Rahmen.SchreibenAsync(_strom, nachricht, abbruch).ConfigureAwait(false);
            Interlocked.Exchange(ref _zuletztGesendet, _uhr.GetTimestamp());
        }
        finally
        {
            _schreiben.Release();
        }
    }

    private async Task LeseschleifeAsync()
    {
        var grund = "Die App hat die Verbindung beendet.";
        try
        {
            while (!_ende.IsCancellationRequested)
            {
                var nachricht = await Rahmen.LesenAsync(_strom, _ende.Token).ConfigureAwait(false);
                if (nachricht is null) break;
                Interlocked.Exchange(ref _zuletztEmpfangen, _uhr.GetTimestamp());
                switch (nachricht)
                {
                    case Ping ping:
                        await SendenAsync(new Pong(ping.Id), _ende.Token).ConfigureAwait(false);
                        break;
                    case Fehler { Id: null } fehler:
                        grund = fehler.Meldung;
                        return;
                    case Fehler { Id: { } id } fehler when _offen.TryGetValue(id, out var wartend):
                        wartend.TrySetResult(fehler);
                        break;
                    case IMitAnfrageId antwort when _offen.TryGetValue(antwort.Id, out var wartend):
                        wartend.TrySetResult(nachricht);
                        break;
                    default:
                        // Unaufgeforderte oder verspätete Antworten (etwa pong) werden verworfen.
                        break;
                }
            }
        }
        catch (UngueltigeNachrichtException fehler)
        {
            grund = fehler.Message;
            await VersuchenAsync(() => SendenAsync(new Fehler(FehlerCode.UngueltigeNachricht, fehler.Message), CancellationToken.None)).ConfigureAwait(false);
        }
        catch (Exception fehler) when (fehler is IOException or OperationCanceledException or ObjectDisposedException)
        {
            grund = _ende.IsCancellationRequested ? "Verbindung getrennt." : "Die Verbindung zur App ist abgebrochen.";
        }
        finally
        {
            Trennen(grund);
        }
    }

    private async Task WacheAsync()
    {
        try
        {
            while (!_ende.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(5), _uhr, _ende.Token).ConfigureAwait(false);
                if (_uhr.GetElapsedTime(Interlocked.Read(ref _zuletztEmpfangen)) > TrennenNach)
                {
                    Trennen("Die App antwortet nicht mehr.");
                    return;
                }
                if (_uhr.GetElapsedTime(Interlocked.Read(ref _zuletztGesendet)) > PingNach)
                {
                    var id = "p" + Interlocked.Increment(ref _naechsteId).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    await SendenAsync(new Ping(id), _ende.Token).ConfigureAwait(false);
                }
            }
        }
        catch (Exception fehler) when (fehler is IOException or OperationCanceledException or ObjectDisposedException)
        {
            Trennen("Die Verbindung zur App ist abgebrochen.");
        }
    }

    private void Trennen(string grund)
    {
        if (Interlocked.Exchange(ref _getrennt, 1) != 0) return;
        _ende.Cancel();
        foreach (var wartend in _offen.Values)
            wartend.TrySetException(new IOException(grund));
        try { _strom.Dispose(); } catch (IOException) { }
        _verbindung?.Dispose();
        Getrennt?.Invoke(this, grund);
    }

    private static async Task VersuchenAsync(Func<Task> aktion)
    {
        try { await aktion().ConfigureAwait(false); }
        catch (Exception fehler) when (fehler is IOException or OperationCanceledException or ObjectDisposedException) { }
    }

    public async ValueTask DisposeAsync()
    {
        Trennen("Verbindung getrennt.");
        foreach (var aufgabe in new[] { _lesen, _wachen })
        {
            if (aufgabe is null) continue;
            try { await aufgabe.ConfigureAwait(false); }
            catch (Exception fehler) when (fehler is IOException or OperationCanceledException or ObjectDisposedException) { }
        }
        _ende.Dispose();
        _schreiben.Dispose();
    }
}
