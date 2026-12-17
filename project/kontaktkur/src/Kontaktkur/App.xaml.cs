using System.Net;
using System.Net.Sockets;
using System.Windows;
using Kontaktkur.Core;
using Kontaktkur.Core.Sicherung;
using Kontaktkur.Core.Verbindung;
using Kontaktkur.Styles;
using Kontaktkur.ViewModels;

namespace Kontaktkur;

/// <summary>Start: Datenordner, Zertifikat, Kopplungen und Server einrichten und das Hauptfenster öffnen.</summary>
public partial class App : Application
{
    private KontaktkurServer? _server;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Erscheinungsbild.Einrichten(this);
        var ordner = Datenordner.Standard();
        var kopplungen = new Kopplungen(ordner);
        var zertifikat = ServerZertifikat.LadenOderErzeugen(ordner);
        _server = new KontaktkurServer(zertifikat, kopplungen, Environment.MachineName, $"Kontaktkur {Programmversion.Text}");
        try
        {
            _server.Starten(IPAddress.Any, KontaktkurServer.StandardPort);
        }
        catch (SocketException)
        {
            MessageBox.Show(
                $"Kontaktkur kann den Port {KontaktkurServer.StandardPort} nicht öffnen. Läuft Kontaktkur schon in einem anderen Fenster?",
                "Kontaktkur", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(1);
            return;
        }
        var modell = new HauptViewModel(_server, kopplungen, ServerZertifikat.Fingerabdruck(zertifikat), new Sicherungen(ordner), ordner);
        MainWindow = new MainWindow { DataContext = modell };
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _server?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        base.OnExit(e);
    }
}
