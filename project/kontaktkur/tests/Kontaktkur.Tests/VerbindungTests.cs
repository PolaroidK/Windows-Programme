using System.Net;
using Kontaktkur.Core.Protokoll;
using Kontaktkur.Core.Verbindung;
using Kontaktkur.Tests.Hilfen;
using Xunit;

namespace Kontaktkur.Tests;

/// <summary>Stufe 3, Einheit verbindung: Kopplungscodes, Anmeldung und Versionsprüfung.</summary>
public sealed class VerbindungTests : IDisposable
{
    private readonly TestOrdner _ordner = new();

    private sealed class TestUhr : TimeProvider
    {
        public DateTimeOffset Jetzt { get; set; } = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Jetzt;
    }

    [Fact(DisplayName = "Ein Kopplungscode gilt einmal und höchstens fünf Minuten")]
    [Trait("Category", "Funktion:verbindung")]
    public void CodeEinmalUndBefristet()
    {
        var uhr = new TestUhr();
        var kopplungen = new Kopplungen(_ordner.Daten, uhr);

        var code = kopplungen.CodeErzeugen();
        Assert.Null(kopplungen.Koppeln("falschfalschfalschfals", "Handy"));
        Assert.NotNull(kopplungen.Koppeln(code, "Handy"));
        Assert.Null(kopplungen.Koppeln(code, "Handy"));

        var abgelaufen = kopplungen.CodeErzeugen();
        uhr.Jetzt += Kopplungen.CodeGueltigkeit + TimeSpan.FromSeconds(1);
        Assert.Null(kopplungen.Koppeln(abgelaufen, "Handy"));

        var verworfen = kopplungen.CodeErzeugen();
        kopplungen.CodeVerwerfen();
        Assert.Null(kopplungen.Koppeln(verworfen, "Handy"));
    }

    [Fact(DisplayName = "Gespeichert wird nur der Hash des Tokens; ein falsches Token meldet sich nicht an")]
    [Trait("Category", "Funktion:verbindung")]
    public void TokenNurAlsHash()
    {
        var kopplungen = new Kopplungen(_ordner.Daten);
        var (id, token) = kopplungen.Koppeln(kopplungen.CodeErzeugen(), "Handy")!.Value;

        Assert.DoesNotContain(token, File.ReadAllText(_ordner.Daten.Kopplungen));
        var neuGeladen = new Kopplungen(_ordner.Daten);
        Assert.NotNull(neuGeladen.Anmelden(id, token, "Handy"));
        Assert.Null(neuGeladen.Anmelden(id, new string('A', 43), "Handy"));
        neuGeladen.Entfernen(id);
        Assert.Null(new Kopplungen(_ordner.Daten).Anmelden(id, token, "Handy"));
    }

    [Theory(DisplayName = "Abgelehnte Verbindungen erhalten den passenden Fehler")]
    [InlineData("code", FehlerCode.UngueltigerCode)]
    [InlineData("token", FehlerCode.NichtGekoppelt)]
    [InlineData("version", FehlerCode.Protokollversion)]
    [Trait("Category", "Funktion:verbindung")]
    public async Task AbgelehnteVerbindungen(string fall, FehlerCode erwartet)
    {
        var zertifikat = ServerZertifikat.LadenOderErzeugen(_ordner.Daten);
        var kopplungen = new Kopplungen(_ordner.Daten);
        await using var server = new KontaktkurServer(zertifikat, kopplungen, "Test-PC", "Kontaktkur 1.0");
        server.Starten(IPAddress.Loopback, 0);
        await using var app = new TestApp(Beispielkontakte.Konten(), []);
        var fingerabdruck = ServerZertifikat.Fingerabdruck(zertifikat);

        var antwort = fall switch
        {
            "code" => await app.VerbindenAsync(server.Port, fingerabdruck, "falschfalschfalschfals"),
            "version" => await app.VerbindenAsync(server.Port, fingerabdruck, kopplungen.CodeErzeugen(), protokoll: 0),
            _ => await TokenUnbekanntAsync(app, server.Port, fingerabdruck),
        };

        Assert.Equal(erwartet, Assert.IsType<Fehler>(antwort).Code);
        Assert.Null(server.AktiveSitzung);
    }

    private static async Task<Nachricht> TokenUnbekanntAsync(TestApp app, int port, string fingerabdruck)
    {
        var fremd = new TestApp(Beispielkontakte.Konten(), []);
        var andererOrdner = new TestOrdner();
        try
        {
            var kopplungen = new Kopplungen(andererOrdner.Daten);
            var zertifikat = ServerZertifikat.LadenOderErzeugen(andererOrdner.Daten);
            await using (var andererServer = new KontaktkurServer(zertifikat, kopplungen, "Anderer PC", "Kontaktkur 1.0"))
            {
                andererServer.Starten(IPAddress.Loopback, 0);
                await fremd.VerbindenAsync(andererServer.Port, ServerZertifikat.Fingerabdruck(zertifikat), kopplungen.CodeErzeugen());
                await fremd.DisposeAsync();
            }
            app.KopplungUebernehmen(fremd);
            return await app.VerbindenAsync(port, fingerabdruck);
        }
        finally
        {
            andererOrdner.Dispose();
        }
    }

    [Fact(DisplayName = "Eine App mit falschem Fingerabdruck baut keine Verbindung auf")]
    [Trait("Category", "Funktion:verbindung")]
    public async Task FalscherFingerabdruck()
    {
        var zertifikat = ServerZertifikat.LadenOderErzeugen(_ordner.Daten);
        var kopplungen = new Kopplungen(_ordner.Daten);
        await using var server = new KontaktkurServer(zertifikat, kopplungen, "Test-PC", "Kontaktkur 1.0");
        server.Starten(IPAddress.Loopback, 0);
        await using var app = new TestApp(Beispielkontakte.Konten(), []);

        await Assert.ThrowsAnyAsync<System.Security.Authentication.AuthenticationException>(
            () => app.VerbindenAsync(server.Port, new string('x', 43), kopplungen.CodeErzeugen()));
        Assert.Empty(kopplungen.Geraete);
    }

    [Fact(DisplayName = "Der QR-Inhalt nennt Version, Adressen, Port, Fingerabdruck, Code und Rechnername")]
    [Trait("Category", "Funktion:verbindung")]
    public void KopplungsLinkNachVertrag()
    {
        var link = KopplungsLink.Erzeugen(["192.168.1.20", "10.0.0.5"], 48623, "fp_-", "code", "Büro PC");
        Assert.Equal("kontaktkur://koppeln?v=1&h=192.168.1.20,10.0.0.5&p=48623&fp=fp_-&c=code&n=B%C3%BCro%20PC", link);
        Assert.True(KopplungsLink.IstPrivat(IPAddress.Parse("172.20.1.1")));
        Assert.False(KopplungsLink.IstPrivat(IPAddress.Parse("8.8.8.8")));
    }

    public void Dispose() => _ordner.Dispose();
}
