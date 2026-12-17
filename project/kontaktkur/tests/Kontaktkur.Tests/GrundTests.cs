using System.Net;
using Kontaktkur.Core.Kontakte;
using Kontaktkur.Core.Protokoll;
using Kontaktkur.Core.Sicherung;
using Kontaktkur.Core.Verbindung;
using Kontaktkur.Tests.Hilfen;
using Xunit;

namespace Kontaktkur.Tests;

/// <summary>Stufe 2: Kernaktion von der Kopplung bis zum aufgeräumten Bestand, danach Neustart und Wiederverbindung.</summary>
public sealed class GrundTests : IDisposable
{
    private readonly TestOrdner _ordner = new();

    [Fact(DisplayName = "Koppeln, alles nach Google umziehen und nach Neustart ohne neuen Code wieder verbinden")]
    [Trait("Category", "Grundtest")]
    public async Task KoppelnUmziehenUndWiederverbinden()
    {
        var app = new TestApp(Beispielkontakte.Konten(), Beispielkontakte.Rohkontakte());
        var kopplungen = new Kopplungen(_ordner.Daten);
        var zertifikat = ServerZertifikat.LadenOderErzeugen(_ordner.Daten);
        var fingerabdruck = ServerZertifikat.Fingerabdruck(zertifikat);
        var geoeffnet = new TaskCompletionSource<Sitzung>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using (var server = new KontaktkurServer(zertifikat, kopplungen, "Test-PC", "Kontaktkur 1.0"))
        {
            server.SitzungGeoeffnet += (s, neu) => geoeffnet.TrySetResult(s);
            server.Starten(IPAddress.Loopback, 0);
            Assert.IsType<Gekoppelt>(await app.VerbindenAsync(server.Port, fingerabdruck, kopplungen.CodeErzeugen()));
            var sitzung = await geoeffnet.Task.WaitAsync(TimeSpan.FromSeconds(10));

            var stand = new Arbeitsstand(await sitzung.KontakteLesenAsync());
            new Zusammenfuehrung(stand, new Telefonnummern()).AlleUmziehen(Beispielkontakte.Google);
            var plan = Aenderungsplan.Erstellen(stand);
            var ergebnis = await Uebertragung.AusfuehrenAsync(sitzung, stand, plan, new Sicherungen(_ordner.Daten));

            Assert.True(ergebnis.Vollstaendig);
            Assert.True(File.Exists(ergebnis.Sicherung.Pfad));
            Assert.All(app.Bestand, r => Assert.Contains(r.KontoTyp, new[] { "com.google", "com.whatsapp" }));
        }
        await app.DisposeAsync();

        // Neustart: neuer Server mit demselben Datenordner, die App meldet sich mit ihrem Token an.
        var wieder = new TestApp(Beispielkontakte.Konten(), []);
        var neuGeoeffnet = new TaskCompletionSource<Sitzung>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gleichesZertifikat = ServerZertifikat.LadenOderErzeugen(_ordner.Daten);
        Assert.Equal(fingerabdruck, ServerZertifikat.Fingerabdruck(gleichesZertifikat));
        await using var neuerServer = new KontaktkurServer(gleichesZertifikat, new Kopplungen(_ordner.Daten), "Test-PC", "Kontaktkur 1.0");
        neuerServer.SitzungGeoeffnet += (s, neu) => neuGeoeffnet.TrySetResult(s);
        neuerServer.Starten(IPAddress.Loopback, 0);
        wieder.KopplungUebernehmen(app);
        Assert.IsType<Angemeldet>(await wieder.VerbindenAsync(neuerServer.Port, fingerabdruck));
        var neueSitzung = await neuGeoeffnet.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Empty((await neueSitzung.KontakteLesenAsync()).Rohkontakte);
        await wieder.DisposeAsync();
    }

    public void Dispose() => _ordner.Dispose();
}
