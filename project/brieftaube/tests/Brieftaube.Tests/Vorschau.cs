using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Brieftaube.App.Views;
using Brieftaube.Core.Auth;
using Brieftaube.Core.Storage;

namespace Brieftaube.Tests;

/// <summary>
/// Vorschau auf ausdrücklichen Aufruf: echter Abgleich gegen die simulierte API mit erfundenen Repositories, danach
/// das echte Hauptfenster außerhalb der Arbeitsfläche gerendert (ohne Fokus und Desktopaufnahme).
/// Programmdaten liegen unter der Build-Ausgabe, angezeigt wird die erfundene Ablage C:\Beispiel\Releases;
/// echte Einstellungen, Ablage und der Windows-Anmeldeinformationsspeicher bleiben unberührt.
/// </summary>
internal static class Vorschau
{
    public static void Erzeugen()
    {
        using var harness = new Harness(new FakeGitHub { Login = "beispiel-konto" });
        var server = harness.Server;
        var apps = server.AddRepository("Apps", isPrivate: true);
        apps.Files[("beispiel-app/v1.2", "project/beispiel-app/signing/release.json")] =
            """{"produkt":"Beispiel-App","apks":[{"art":"App","modul":"app","datei":"Beispiel-App_{version}_APP.apk"}]}""";
        server.AddRelease(apps, "beispiel-app/v1.2", "Beispiel-App 1.2", ("Beispiel-App_1.2_APP.apk", Harness.Bytes("apk")));
        var tools = server.AddRepository("Tools");
        server.AddRelease(tools, "demo-werkzeug/v2.0", "Demo-Werkzeug 2.0", ("Demo-Werkzeug-2.0.msi", Harness.Bytes("msi 2.0")));
        harness.RunAsync().GetAwaiter().GetResult();

        // Zweiter Lauf: Vorhandenes ist aktuell, dazu neue Releases mit allen Zuständen.
        server.AddRelease(tools, "notizblock/v1.0", "Notizblock 1.0", ("Notizblock-1.0.msi", Harness.Bytes("msi 1.0")));
        server.AddRelease(tools, "kalender/v0.9", "Kalender 0.9");
        var chat = server.AddRepository("Chat");
        var (zip, manifest) = FakeGitHub.UserApp("Quiz", "1.3", 13, ("main.js", "app"));
        server.AddRelease(chat, "quiz/v1.3", "Quiz 1.3", ("quiz-userapp.zip", zip), ("quiz-freigabe.json", manifest));
        server.AddRelease(apps, "lernkarten/v3.1", "Lernkarten 3.1", ("Lernkarten_3.1_APP.apk", Harness.Bytes("apk 3.1")));
        harness.RunAsync().GetAwaiter().GetResult();

        // Relative Pack-URIs wie /Assets/Brieftaube.ico gehören zur App-Assembly, nicht zu diesem Testprogramm. WPF legt
        // sie beim ersten Zugriff fest; der Setter lässt danach keine Änderung zu.
        typeof(Application).GetField("_resourceAssembly", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, typeof(App.App).Assembly);
        // Eine schlichte Application trägt nur das Thema. Die echte App wird nicht konstruiert: ihr Start (Einzelinstanz,
        // Infobereich, Dienste des angemeldeten Benutzers) liefe sonst mit der ersten Nachrichtenschleife an.
        var host = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Brieftaube;component/Styles/Theme.xaml") });
        var app = (App.App)RuntimeHelpers.GetUninitializedObject(typeof(App.App));
        app.Services = new App.AppServices(harness.Paths with { DefaultReleaseRoot = @"C:\Beispiel\Releases" },
            new MemoryTokenStore(new StoredCredential(StoredCredential.PersonalToken, server.ValidToken)));
        var window = new MainWindow(app)
        {
            Width = 1120,
            Height = 540,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = -20000,
            ShowActivated = false,
            ShowInTaskbar = false,
        };
        string? output = null;
        // Mit laufender Nachrichtenschleife wie im Programm: erst dann sind Fenster und Tabelle geladen und die
        // Sternspalten verteilt. Gerendert wird nach dem ersten Zeichnen und einer kurzen Ruhepause.
        window.ContentRendered += (_, _) =>
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                try
                {
                    output = Speichern(window);
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            };
            timer.Start();
        };
        // Ohne Application.Run: dessen Start (Einzelinstanz, Infobereich, echte Dienste) bleibt der Vorschau fern.
        try
        {
            window.Show();
            Dispatcher.Run();
        }
        finally
        {
            app.Services.Dispose();
        }
        Console.WriteLine(output ?? throw new InvalidOperationException("Die Vorschau wurde nicht gerendert."));
    }

    /// <summary>Nur der Fensterinhalt samt Rand auf dem Fensterhintergrund, ohne Fensterrahmen des Systems.</summary>
    private static string Speichern(Window window)
    {
        var content = (FrameworkElement)window.Content;
        var margin = content.Margin;
        var width = (int)(content.ActualWidth + margin.Left + margin.Right);
        var height = (int)(content.ActualHeight + margin.Top + margin.Bottom);
        var background = new DrawingVisual();
        using (var context = background.RenderOpen()) context.DrawRectangle(window.Background, null, new Rect(0, 0, width, height));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(background);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var output = Path.Combine(BuildOrdner(), "preview-candidate.png");
        using var stream = new FileStream(output, FileMode.Create);
        encoder.Save(stream);
        return output;
    }

    /// <summary>build/brieftaube/ über der Ausgabe build/brieftaube/bin/Brieftaube.Tests/….</summary>
    private static string BuildOrdner()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && directory.Name != "bin") directory = directory.Parent;
        return directory?.Parent?.FullName ?? throw new InvalidOperationException("Ausgabe liegt nicht unter build/brieftaube/bin.");
    }
}
