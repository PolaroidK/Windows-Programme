using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using UpdateChecker.Models;
using UpdateChecker.Services;

namespace UpdateChecker.Tests;

internal static class UiVerification
{
    internal static Application CreateApplication()
    {
        // Die produktive App würde beim Dispatcherstart echte Einstellungen laden.
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/UpdateChecker;component/Styles/Theme.xaml")
        });
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        return app;
    }

    internal static void Await(Task task)
    {
        Pump(() => task.IsCompleted);
        task.GetAwaiter().GetResult();
    }

    private static void Pump(Func<bool> done)
    {
        if (done()) return;
        var frame = new DispatcherFrame();
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
        timer.Tick += (_, _) => { if (done() || deadline.Elapsed.TotalSeconds >= 30) frame.Continue = false; };
        timer.Start();
        try { Dispatcher.PushFrame(frame); } finally { timer.Stop(); }
        if (!done()) throw new TimeoutException("WPF-Prüfung überschreitet 30 Sekunden.");
    }

    private static MainWindow CreateWindow(string root, HttpClient http)
    {
        string android = Path.Combine(root, "ui-android");
        Fixtures.Package(android, "Demo/App/Demo_1.0_APP.apk", "org.example.demo", "1.0");
        Fixtures.Package(android, "Demo/Watch/Demo_2.0_WATCH.apk", "org.example.demo", "2.0");
        var settings = new SettingsService(Path.Combine(root, "ui-profile"));
        settings.Save(new AppSettings { AndroidFolder = android, AutoCheck = false, RememberLogin = false, SolvexEmail = "qa@example.invalid" });
        var service = new SolvexService(settings, http);
        Await(service.SignInAsync("qa@example.invalid", "synthetic-password", false));
        return new MainWindow(settings, service, Fixtures.Comparison())
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -32000, Top = -32000, ShowActivated = false, ShowInTaskbar = false
        };
    }

    private static HttpClient Client() => new(new FakeHttp((request, _) => FakeHttp.Json(request.RequestUri!.Host switch
    {
        "identitytoolkit.googleapis.com" => Fixtures.Login,
        "securetoken.googleapis.com" => Fixtures.Refresh,
        _ => request.RequestUri.AbsolutePath.EndsWith("/windowsApps") ? Fixtures.WindowsPage() : Fixtures.Page()
    })));

    private static T Control<T>(MainWindow window, string name) where T : FrameworkElement => (T)window.FindName(name);
    private static void Click(MainWindow window, string name) => Control<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }

    private static void Compare(MainWindow window)
    {
        Click(window, "RunButton");
        Pump(() => Control<Button>(window, "RunButton").IsEnabled);
        Require(Control<DataGrid>(window, "ResultsGrid").Items.Count == 3, "Windows, Android-App und Watch fehlen im echten Abgleich.");
        Require(Control<TextBlock>(window, "InfoText").Text.Length == 0, "Der synthetische Abgleich meldet einen Fehler.");
    }

    internal static IEnumerable<string> Run(string root)
    {
        using var http = Client();
        var window = CreateWindow(root, http);
        try
        {
            window.Show();
            Compare(window);
            yield return "Echter WPF-Abgleich zeigt Windows, Android-App und Watch aus synthetischen Eingaben";
            Click(window, "WindowsNav");
            Require(Control<DataGrid>(window, "ResultsGrid").Items.Count == 1, "Windows-Navigation filtert nicht.");
            Click(window, "AndroidNav");
            Require(Control<DataGrid>(window, "ResultsGrid").Items.Count == 2, "Android-Navigation filtert nicht.");
            Control<TextBox>(window, "SearchBox").Text = "nicht vorhanden";
            Require(Control<DataGrid>(window, "ResultsGrid").Items.Count == 0, "Echte Suche filtert nicht.");
            Control<TextBox>(window, "SearchBox").Text = "Demo";
            Require(Control<DataGrid>(window, "ResultsGrid").Items.Count == 2, "Suchrücknahme stellt Ergebnisse nicht wieder her.");
            yield return "WPF-Navigation und Suche filtern die tatsächlich angezeigten Ergebnisse";
        }
        finally { window.Close(); }
    }

    internal static void Capture(Application app, string root, string destination)
    {
        if (!destination.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || Path.Exists(destination))
            throw new IOException("Für die Vorschau eine neue PNG-Datei wählen.");
        using var http = Client();
        var window = CreateWindow(root, http);
        try
        {
            app.MainWindow = window;
            window.Show();
            Compare(window);
            window.UpdateLayout();
            Await(Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task);
            var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(window);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using var output = new FileStream(destination, FileMode.CreateNew);
            encoder.Save(output);
            Console.WriteLine("Echte WPF-Vorschau mit synthetischen Paketen, isoliertem Profil und simuliertem Solvex erzeugt.");
        }
        finally { window.Close(); }
    }
}
