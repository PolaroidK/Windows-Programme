using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using UpdateChecker.Models;
using UpdateChecker.Services;
using Xunit;

namespace UpdateChecker.Tests;

internal static class Fixtures
{
    internal static string Package(string root, string relative, string? package = null, string version = "1.0")
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using var stream = zip.CreateEntry("AndroidManifest.xml").Open();
        if (package is not null) stream.Write(BinaryManifest(package, version));
        return path;
    }

    internal static byte[] BinaryManifest(string package, string version)
    {
        string[] strings = ["manifest", "package", "versionName", "versionCode", package, version];
        using var text = new MemoryStream(); using var tw = new BinaryWriter(text, Encoding.UTF8, true);
        var offsets = new List<int>();
        foreach (var s in strings) { offsets.Add((int)text.Position); var bytes = Encoding.UTF8.GetBytes(s); tw.Write((byte)s.Length); tw.Write((byte)bytes.Length); tw.Write(bytes); tw.Write((byte)0); }
        while (text.Length % 4 != 0) tw.Write((byte)0);
        using var chunks = new MemoryStream(); using var w = new BinaryWriter(chunks, Encoding.UTF8, true);
        w.Write((ushort)1); w.Write((ushort)28); w.Write(28 + offsets.Count * 4 + (int)text.Length);
        w.Write(strings.Length); w.Write(0); w.Write(0x100); w.Write(28 + offsets.Count * 4); w.Write(0);
        foreach (var offset in offsets) w.Write(offset); w.Write(text.ToArray());
        w.Write((ushort)0x102); w.Write((ushort)16); w.Write(96); w.Write(1); w.Write(uint.MaxValue);
        w.Write(uint.MaxValue); w.Write(0); w.Write((ushort)20); w.Write((ushort)20); w.Write((ushort)3); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0);
        void Attribute(int name, uint raw, byte type, uint value) { w.Write(uint.MaxValue); w.Write(name); w.Write(raw); w.Write((ushort)8); w.Write((byte)0); w.Write(type); w.Write(value); }
        Attribute(1, 4, 3, 4); Attribute(2, 5, 3, 5); Attribute(3, uint.MaxValue, 0x10, 21);
        using var result = new MemoryStream(); using var rw = new BinaryWriter(result);
        rw.Write((ushort)3); rw.Write((ushort)8); rw.Write(8 + (int)chunks.Length); rw.Write(chunks.ToArray());
        return result.ToArray();
    }

    internal static SolvexApp App(string id = "org.example.demo", string name = "Demo", string? version = "2.0", string? watch = "3.0", string publisherId = "Solvex") =>
        new() { Id = id, Name = name, Version = version, WatchVersion = watch, Developer = "Alex", PublisherId = publisherId, Url = "https://example.invalid/app" };

    internal static SolvexWindowsApp WindowsApp(string name = "Demo", string? version = "2.0", string developer = "Alex", string publisherId = "Solvex") =>
        new() { Id = "demo", Name = name, Version = version, Developer = developer, PublisherId = publisherId, FileName = "Demo.zip", ArchiveUrl = "https://example.invalid/Demo.zip" };

    internal static ComparisonService Comparison() => new(() => [new("Demo", "1.0", "Solvex", ""), new("Fehlend", "1.0", "Testfirma", ""), new("Google Chrome", "140.0", "Google LLC", "")]);

    internal const string Login = "{\"idToken\":\"synthetic-id\",\"refreshToken\":\"synthetic-refresh\",\"expiresIn\":\"3600\"}";
    internal const string Refresh = "{\"id_token\":\"synthetic-new-id\",\"refresh_token\":\"synthetic-rotated-refresh\",\"expires_in\":\"3600\"}";
    internal static string Page(string name = "Demo", string? token = null) => JsonSerializer.Serialize(new {
        documents = new[] { new { name = "projects/test/databases/(default)/documents/apps/demo", fields = new {
            appName = new { stringValue = name }, packageName = new { stringValue = "org.example.demo" }, publisherId = new { stringValue = "Solvex" },
            version = new { stringValue = "2.0" }, watchVersion = new { stringValue = "3.0" }, ownerEmail = new { stringValue = "Alex" }
        }}}, nextPageToken = token
    });
    internal static string WindowsPage() => JsonSerializer.Serialize(new {
        documents = new[] { new { name = "projects/test/databases/(default)/documents/windowsApps/demo", fields = new {
            name = new { stringValue = "Demo" }, version = new { stringValue = "2.0" }, description = new { stringValue = "Test-App" },
            ownerEmail = new { stringValue = "alex@example.invalid" }, publisherId = new { stringValue = "Solvex" }, archiveUrl = new { stringValue = "https://example.invalid/Demo.zip" }, fileName = new { stringValue = "Demo.zip" }
        }}}
    });
}

/// <summary>Eigener neuer Arbeitsordner unter build/update-checker/test-work/; wird nach dem Test entfernt.</summary>
internal sealed class TestOrdner : IDisposable
{
    internal TestOrdner()
    {
        Root = Path.Combine(Build, "test-work", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    /// <summary>build/update-checker/ im Repository-Stamm.</summary>
    internal static string Build
    {
        get
        {
            var repository = new DirectoryInfo(AppContext.BaseDirectory);
            while (repository is not null && !Directory.Exists(Path.Combine(repository.FullName, "project", "update-checker"))) repository = repository.Parent;
            if (repository is null) throw new DirectoryNotFoundException("Repository-Stamm nicht gefunden.");
            return Path.Combine(repository.FullName, "build", "update-checker");
        }
    }

    internal string Root { get; }

    internal string Folder(string name) { var path = Path.Combine(Root, name); Directory.CreateDirectory(path); return path; }

    public void Dispose()
    {
        if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
    }
}

/// <summary>Ein gemeinsamer STA-Thread mit WPF-Application und dem Design der Anwendung; ohne echte Einstellungen.</summary>
internal static class WpfHost
{
    private static readonly Lazy<Dispatcher> Host = new(Start);

    private static Dispatcher Start()
    {
        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/UpdateChecker;component/Styles/Theme.xaml") });
            dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        }) { IsBackground = true, Name = "WPF-Prüfung" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        return dispatcher!;
    }

    internal static Task RunAsync(Func<Task> action) => Host.Value.InvokeAsync(action).Task.Unwrap();

    internal static Task RunAsync(Action action) => Host.Value.InvokeAsync(action).Task;

    internal static async Task Until(Func<bool> done)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!done())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(30)) throw new TimeoutException("WPF-Prüfung überschreitet 30 Sekunden.");
            await Task.Delay(10);
        }
    }

    internal static HttpClient Client() => new(new FakeHttp((request, _) => FakeHttp.Json(request.RequestUri!.Host switch
    {
        "identitytoolkit.googleapis.com" => Fixtures.Login,
        "securetoken.googleapis.com" => Fixtures.Refresh,
        _ => request.RequestUri.AbsolutePath.EndsWith("/windowsApps") ? Fixtures.WindowsPage() : Fixtures.Page()
    })));

    /// <summary>Hauptfenster außerhalb der Arbeitsfläche, ohne Fokus und Taskleisteneintrag.</summary>
    internal static MainWindow Window(SettingsService settings, SolvexService solvex)
    {
        var window = new MainWindow(settings, solvex, Fixtures.Comparison())
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -32000, Top = -32000, ShowActivated = false, ShowInTaskbar = false
        };
        window.Show();
        return window;
    }

    internal static T Control<T>(Window window, string name) where T : FrameworkElement => (T)window.FindName(name);

    /// <summary>Startet den Abgleich über die Schaltfläche und wartet, bis er beendet ist.</summary>
    internal static async Task CompareAsync(Window window)
    {
        var button = Control<Button>(window, "RunButton");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(() => button.IsEnabled);
    }
}

[CollectionDefinition("WPF", DisableParallelization = true)]
public sealed class WpfCollection;

internal sealed class FakeHttp(Func<HttpRequestMessage, int, HttpResponseMessage> handle) : HttpMessageHandler
{
    internal int Calls { get; private set; }
    internal static HttpResponseMessage Json(string value, HttpStatusCode code = HttpStatusCode.OK) => new(code) { Content = new StringContent(value, Encoding.UTF8, "application/json") };
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(handle(request, ++Calls));
    }
}
