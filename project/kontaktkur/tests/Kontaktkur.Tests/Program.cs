using System.Net;
using Kontaktkur.Core.Verbindung;
using Kontaktkur.Tests.Hilfen;

namespace Kontaktkur.Tests;

/// <summary>Einstieg nur für Vorschau und Aufnahmen: <c>dotnet run … -- --vorschau</c>.</summary>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        using var vorschau = new OberflaecheTests();
        switch (args)
        {
            case ["--vorschau"]:
                await vorschau.Vorschau("preview-candidate", dunkel: false, bereich: 0);
                return 0;
            case ["--vorschau-alle"]:
                // Prüfbilder aller Bereiche in hell und dunkel, nur zur Sichtprüfung.
                foreach (var dunkel in new[] { false, true })
                    for (var bereich = 0; bereich < 5; bereich++)
                        await vorschau.Vorschau($"preview-{(dunkel ? "dunkel" : "hell")}-{bereich}", dunkel, bereich,
                            vorgemerkt: bereich == 0, dialoge: bereich == 0);
                return 0;
            case ["--aufnahme-pc"]:
                await AufnahmePc();
                return 0;
            default:
                return 2;
        }
    }

    /// <summary>
    /// Kontaktkur-Server mit dem erfundenen Namen „Arbeitszimmer-PC“ für Store-Aufnahmen der App im Emulator: lauscht
    /// nur auf 127.0.0.1, das der Emulator als 10.0.2.2 erreicht, gibt den Kopplungslink aus und endet nach zehn
    /// Minuten oder beim Abbruch. Daten liegen im Testordner unter build/ und werden danach entfernt.
    /// </summary>
    private static async Task AufnahmePc()
    {
        using var ordner = new TestOrdner();
        var kopplungen = new Kopplungen(ordner.Daten);
        var zertifikat = ServerZertifikat.LadenOderErzeugen(ordner.Daten);
        await using var server = new KontaktkurServer(zertifikat, kopplungen, "Arbeitszimmer-PC", "Kontaktkur 1.0");
        server.Starten(IPAddress.Loopback, 0);
        Console.WriteLine(KopplungsLink.Erzeugen(["10.0.2.2"], server.Port, ServerZertifikat.Fingerabdruck(zertifikat),
            kopplungen.CodeErzeugen(), "Arbeitszimmer-PC"));
        await Task.Delay(TimeSpan.FromMinutes(10));
    }
}
