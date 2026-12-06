using UpdateChecker.Models;
using UpdateChecker.Services;
using Xunit;

namespace UpdateChecker.Tests;

/// <summary>Stufe 2: Abgleich und erneutes Laden mit isoliertem Profil und simuliertem Katalog.</summary>
public sealed class GrundTests : IDisposable
{
    private readonly TestOrdner _ordner = new();

    [Fact(DisplayName = "Abgleich und Anmeldung bleiben nach erneutem Laden verfügbar")]
    [Trait("Category", "Grundtest")]
    public async Task AbgleichUndNeustart()
    {
        var android = _ordner.Folder("android");
        Fixtures.Package(android, "Demo/App/Demo_1.0_APP.apk", "org.example.demo", "1.0");
        Fixtures.Package(android, "Demo/Watch/Demo_2.0_WATCH.apk", "org.example.demo", "2.0");
        var profile = _ordner.Folder("profil");
        var settings = new SettingsService(profile);
        settings.Save(new AppSettings { AndroidFolder = android, AutoCheck = false, RememberLogin = true, SolvexEmail = "qa@example.invalid" });
        using var http = WpfHost.Client();
        var service = new SolvexService(settings, http);
        await service.SignInAsync("qa@example.invalid", "synthetic-password", true);
        var restored = new SettingsService(profile);
        Assert.Equal(android, restored.Load().AndroidFolder);
        var next = new SolvexService(restored, http);
        Assert.True(await next.HasSavedLoginAsync());
        Assert.Single(Fixtures.Comparison().CompareWindows(await next.GetWindowsAppsAsync(), "Solvex"));
        Assert.Equal(2, new ComparisonService().CompareAndroid(android, await next.GetAppsAsync(), "Solvex").Count);
    }

    public void Dispose() => _ordner.Dispose();
}
