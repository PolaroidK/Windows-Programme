using System.Net;
using System.Windows;
using System.Windows.Threading;
using Kontaktkur.Core.Kontakte;
using Kontaktkur.Core.Sicherung;
using Kontaktkur.Core.Verbindung;
using Kontaktkur.ViewModels;
using Xunit;

namespace Kontaktkur.Tests.Hilfen;

[CollectionDefinition("WPF", DisableParallelization = true)]
public sealed class WpfSammlung;

/// <summary>Ein STA-Thread mit WPF-Anwendung und dem Design von Kontaktkur für alle Oberflächenprüfungen.</summary>
internal static class WpfHost
{
    private static readonly Lazy<Dispatcher> Host = new(Start);

    private static Dispatcher Start()
    {
        Dispatcher? dispatcher = null;
        using var bereit = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Kontaktkur.Styles.Erscheinungsbild.Anwenden(app, dunkel: false);
            dispatcher = Dispatcher.CurrentDispatcher;
            bereit.Set();
            Dispatcher.Run();
        }) { IsBackground = true, Name = "WPF-Prüfung" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        bereit.Wait();
        return dispatcher!;
    }

    internal static Task RunAsync(Func<Task> aktion) => Host.Value.InvokeAsync(aktion).Task.Unwrap();

    internal static async Task Bis(Func<bool> erfuellt, string was)
    {
        var uhr = System.Diagnostics.Stopwatch.StartNew();
        while (!erfuellt())
        {
            if (uhr.Elapsed > TimeSpan.FromSeconds(30)) throw new TimeoutException($"WPF-Prüfung wartet zu lange auf: {was}");
            await Task.Delay(10);
        }
    }
}

/// <summary>Dialoge ohne Fenster: bestätigt Pläne und Fragen und merkt sich Meldungen.</summary>
internal sealed class FensterAttrappe : IFensterDienst
{
    public List<string> Meldungen { get; } = [];

    public Aenderungsplan? BestaetigterPlan { get; private set; }

    public IDisposable KopplungZeigen(string link, IReadOnlyList<string> adressen, Action geschlossen) => new Leer();

    public bool PlanBestaetigen(Aenderungsplan plan)
    {
        BestaetigterPlan = plan;
        return true;
    }

    public bool Frage(string text) => true;

    public void Meldung(string text) => Meldungen.Add(text);

    public void OrdnerOeffnen(string pfad)
    {
    }

    private sealed class Leer : IDisposable
    {
        public void Dispose()
        {
        }
    }
}

/// <summary>Server, Ansichtsmodell und gekoppelte Test-App in einem eigenen Datenordner.</summary>
internal sealed class Aufbau : IAsyncDisposable
{
    private Aufbau(TestOrdner ordner, KontaktkurServer server, HauptViewModel modell, TestApp app, FensterAttrappe fenster)
    {
        Ordner = ordner;
        Server = server;
        Modell = modell;
        App = app;
        Fenster = fenster;
    }

    public TestOrdner Ordner { get; }

    public KontaktkurServer Server { get; }

    public HauptViewModel Modell { get; }

    public TestApp App { get; }

    public FensterAttrappe Fenster { get; }

    /// <summary>Muss auf dem WPF-Thread laufen; wartet, bis die Kontakte geladen sind.</summary>
    public static async Task<Aufbau> StartenAsync(TestOrdner ordner, TestApp app)
    {
        var kopplungen = new Kopplungen(ordner.Daten);
        var zertifikat = ServerZertifikat.LadenOderErzeugen(ordner.Daten);
        var server = new KontaktkurServer(zertifikat, kopplungen, "Test-PC", "Kontaktkur 1.0");
        server.Starten(IPAddress.Loopback, 0);
        var fenster = new FensterAttrappe();
        var modell = new HauptViewModel(server, kopplungen, ServerZertifikat.Fingerabdruck(zertifikat), new Sicherungen(ordner.Daten), ordner.Daten)
        {
            Fenster = fenster,
        };
        await app.VerbindenAsync(server.Port, ServerZertifikat.Fingerabdruck(zertifikat), kopplungen.CodeErzeugen());
        await WpfHost.Bis(() => modell.HatKontakte && !modell.Beschaeftigt, "geladene Kontakte");
        return new Aufbau(ordner, server, modell, app, fenster);
    }

    public async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        await Server.DisposeAsync();
    }
}
