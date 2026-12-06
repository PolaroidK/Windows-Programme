using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using UpdateChecker.Models;
using UpdateChecker.Services;
using Xunit;

namespace UpdateChecker.Tests;

/// <summary>Erstellt auf ausdrücklichen Aufruf eine isolierte Vorschau.</summary>
[Collection("WPF")]
public sealed class OberflaecheTests : IDisposable
{
    private readonly TestOrdner _ordner = new();

    internal Task Vorschau() => WpfHost.RunAsync(async () =>
    {
        var android = _ordner.Folder("android");
        Fixtures.Package(android, "Demo/App/Demo_1.0_APP.apk", "org.example.demo", "1.0");
        Fixtures.Package(android, "Demo/Watch/Demo_2.0_WATCH.apk", "org.example.demo", "2.0");
        var settings = new SettingsService(_ordner.Folder("profil"));
        settings.Save(new AppSettings { AndroidFolder = android, AutoCheck = false, RememberLogin = false, SolvexEmail = "qa@example.invalid" });
        using var http = WpfHost.Client();
        var solvex = new SolvexService(settings, http);
        await solvex.SignInAsync("qa@example.invalid", "synthetic-password", false);
        var window = WpfHost.Window(settings, solvex);
        try
        {
            await WpfHost.CompareAsync(window);
            await VorschauAsync(window);
        }
        finally { window.Close(); }
    });

    /// <summary>Nur auf Wunsch (UPDATECHECKER_VORSCHAU=1): rendert das Fenster nach build/update-checker/preview-candidate.png.</summary>
    private static async Task VorschauAsync(Window window)
    {
        window.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = new FileStream(Path.Combine(TestOrdner.Build, "preview-candidate.png"), FileMode.Create);
        encoder.Save(output);
    }

    public void Dispose() => _ordner.Dispose();
}
