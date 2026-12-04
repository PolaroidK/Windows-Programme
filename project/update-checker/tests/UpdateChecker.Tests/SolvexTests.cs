using System.Net;
using System.Net.Http;
using UpdateChecker.Services;
using Xunit;

namespace UpdateChecker.Tests;

/// <summary>Stufe 3, Einheit solvex: Anmeldung, Tokenpflege und Katalogabruf gegen simuliertes HTTP.</summary>
public sealed class SolvexTests : IDisposable
{
    private readonly TestOrdner _ordner = new();

    private static FakeHttp Standard() => new((request, _) => FakeHttp.Json(request.RequestUri!.Host switch
    {
        "identitytoolkit.googleapis.com" => Fixtures.Login,
        "securetoken.googleapis.com" => Fixtures.Refresh,
        _ => request.RequestUri.AbsolutePath.EndsWith("/windowsApps") ? Fixtures.WindowsPage() : Fixtures.Page()
    }));

    [Fact(DisplayName = "Anmeldung speichert nur das geschützte Refresh-Token und liest beide Kataloge")]
    [Trait("Category", "Funktion:solvex")]
    public async Task AnmeldungUndKataloge()
    {
        var settings = new SettingsService(_ordner.Folder("profil"));
        using var http = new HttpClient(Standard());
        var service = new SolvexService(settings, http);
        await service.SignInAsync("qa@example.invalid", "synthetic-password", true);
        Assert.Equal("synthetic-refresh", settings.LoadRefreshToken());

        var app = (await service.GetAppsAsync()).Single();
        Assert.Equal(("org.example.demo", "2.0", "3.0", "Solvex"), (app.Id, app.Version, app.WatchVersion, app.PublisherId));
        var windows = (await service.GetWindowsAppsAsync()).Single();
        Assert.Equal(("Demo", "2.0", "Solvex"), (windows.Name, windows.Version, windows.PublisherId));
        Assert.EndsWith("Demo.zip", windows.ArchiveUrl);
        Assert.StartsWith("de.solvex.updatechecker/", SolvexService.UserAgent, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "Abmeldung sperrt den Abruf; eine gespeicherte Anmeldung wird erneuert und rotiert")]
    [Trait("Category", "Funktion:solvex")]
    public async Task AbmeldungUndGespeicherteAnmeldung()
    {
        var settings = new SettingsService(_ordner.Folder("profil"));
        using var http = new HttpClient(Standard());
        var service = new SolvexService(settings, http);
        await service.SignInAsync("qa@example.invalid", "synthetic-password", true);
        service.SignOut();
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetAppsAsync());

        settings.SaveRefreshToken("synthetic-old");
        Assert.True(await service.HasSavedLoginAsync());
        Assert.Equal("synthetic-rotated-refresh", settings.LoadRefreshToken());
    }

    [Fact(DisplayName = "Nach 401 wird die Sitzung genau einmal erneuert, alle Seiten gelesen und Merken lässt sich umschalten")]
    [Trait("Category", "Funktion:solvex")]
    public async Task ErneuerungPaginierungUndMerken()
    {
        var settings = new SettingsService(_ordner.Folder("profil"));
        var pages = 0; var refreshes = 0;
        using var http = new HttpClient(new FakeHttp((request, _) =>
        {
            if (request.RequestUri!.Host == "identitytoolkit.googleapis.com") return FakeHttp.Json(Fixtures.Login);
            if (request.RequestUri.Host == "securetoken.googleapis.com") { refreshes++; return FakeHttp.Json(Fixtures.Refresh); }
            if (++pages == 1) return FakeHttp.Json("{\"error\":\"synthetic-private-body\"}", HttpStatusCode.Unauthorized);
            return FakeHttp.Json(Fixtures.Page(pages == 2 ? "Erste" : "Zweite", pages == 2 ? "next token/+" : null));
        }));
        var session = new SolvexService(settings, http);
        await session.SignInAsync("qa@example.invalid", "synthetic-password", false);

        Assert.Equal(2, (await session.GetAppsAsync()).Count);
        Assert.Equal((1, 3), (refreshes, pages));
        Assert.Null(settings.LoadRefreshToken());

        session.SetRememberLogin(true);
        Assert.Equal("synthetic-rotated-refresh", settings.LoadRefreshToken());
        session.SetRememberLogin(false);
        Assert.Null(settings.LoadRefreshToken());
    }

    [Fact(DisplayName = "Store- und Anmeldefehler geben keine Antwortinhalte preis")]
    [Trait("Category", "Funktion:solvex")]
    public async Task FehlerOhneAntwortinhalte()
    {
        var settings = new SettingsService(_ordner.Folder("profil"));
        using var failed = new HttpClient(new FakeHttp((request, _) => request.RequestUri!.Host == "identitytoolkit.googleapis.com"
            ? FakeHttp.Json(Fixtures.Login) : FakeHttp.Json("synthetic-private-body", HttpStatusCode.Forbidden)));
        var denial = new SolvexService(settings, failed);
        await denial.SignInAsync("qa@example.invalid", "synthetic-password", false);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => denial.GetAppsAsync());
        Assert.DoesNotContain("synthetic-private-body", error.Message);
        Assert.Contains("403", error.Message);

        using var rejected = new HttpClient(new FakeHttp((_, _) => FakeHttp.Json("{\"error\":{\"message\":\"INVALID_LOGIN_CREDENTIALS\"}}", HttpStatusCode.BadRequest)));
        var login = await Assert.ThrowsAsync<InvalidOperationException>(() => new SolvexService(settings, rejected).SignInAsync("qa@example.invalid", "synthetic-wrong"));
        Assert.Equal("E-Mail oder Passwort stimmt nicht.", login.Message);
    }

    [Fact(DisplayName = "Abgelaufenes Token wird vor dem Abruf erneuert und der Abruf lässt sich abbrechen")]
    [Trait("Category", "Funktion:solvex")]
    public async Task AblaufUndAbbruch()
    {
        var settings = new SettingsService(_ordner.Folder("profil"));
        var calls = 0;
        using var http = new HttpClient(new FakeHttp((request, _) =>
        {
            if (request.RequestUri!.Host == "identitytoolkit.googleapis.com") return FakeHttp.Json(Fixtures.Login.Replace("3600", "0"));
            if (request.RequestUri.Host == "securetoken.googleapis.com") { calls++; return FakeHttp.Json(Fixtures.Refresh); }
            return FakeHttp.Json(Fixtures.Page());
        }));
        var service = new SolvexService(settings, http);
        await service.SignInAsync("qa@example.invalid", "synthetic-password", false);
        await service.GetAppsAsync();
        Assert.Equal(1, calls);

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetAppsAsync(cancelled.Token));
    }

    public void Dispose() => _ordner.Dispose();
}
