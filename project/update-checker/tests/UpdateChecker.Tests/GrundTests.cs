using System.Windows.Controls;
using UpdateChecker.Models;
using UpdateChecker.Services;
using Xunit;

namespace UpdateChecker.Tests;

/// <summary>Stufe 2: ein Abgleich im echten Hauptfenster mit synthetischen Paketen und simuliertem Solvex, danach Neustart.</summary>
[Collection("WPF")]
public sealed class GrundTests : IDisposable
{
    private readonly TestOrdner _ordner = new();

    [Fact(DisplayName = "Abgleich zeigt Windows-, App- und Watch-Ergebnis; nach Neustart bleiben Einstellungen und Anmeldung erhalten")]
    [Trait("Category", "Grundtest")]
    public async Task AbgleichUndNeustart()
    {
        var android = _ordner.Folder("android");
        Fixtures.Package(android, "Demo/App/Demo_1.0_APP.apk", "org.example.demo", "1.0");
        Fixtures.Package(android, "Demo/Watch/Demo_2.0_WATCH.apk", "org.example.demo", "2.0");
        var profile = _ordner.Folder("profil");
        new SettingsService(profile).Save(new AppSettings { AndroidFolder = android, AutoCheck = false, RememberLogin = true, SolvexEmail = "qa@example.invalid" });

        await WpfHost.RunAsync(async () =>
        {
            using (var http = WpfHost.Client())
            {
                var settings = new SettingsService(profile);
                var solvex = new SolvexService(settings, http);
                await solvex.SignInAsync("qa@example.invalid", "synthetic-password", true);
                var window = WpfHost.Window(settings, solvex);
                try
                {
                    await WpfHost.CompareAsync(window);
                    Assert.Equal(3, WpfHost.Control<DataGrid>(window, "ResultsGrid").Items.Count);
                    Assert.Equal("", WpfHost.Control<TextBlock>(window, "InfoText").Text);
                }
                finally { window.Close(); }
            }

            using (var http = WpfHost.Client())
            {
                var settings = new SettingsService(profile);
                var window = WpfHost.Window(settings, new SolvexService(settings, http));
                try
                {
                    Assert.Equal(android, WpfHost.Control<TextBox>(window, "AndroidFolderBox").Text);
                    Assert.Equal("Anmeldung gespeichert", WpfHost.Control<TextBlock>(window, "LoginStateText").Text);
                    await WpfHost.CompareAsync(window);
                    Assert.Equal(3, WpfHost.Control<DataGrid>(window, "ResultsGrid").Items.Count);
                    Assert.Equal("", WpfHost.Control<TextBlock>(window, "InfoText").Text);
                }
                finally { window.Close(); }
            }
        });
    }

    public void Dispose() => _ordner.Dispose();
}
