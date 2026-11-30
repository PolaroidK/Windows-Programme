using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using UpdateChecker.Models;
using UpdateChecker.Services;

namespace UpdateChecker.Tests;

internal static class Program
{
    private static readonly List<string> Passed = [];
    private static string Root = "";
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    private static async Task Case(string name, Func<Task> action) { await action(); Passed.Add(name); Console.WriteLine("PASS " + name); }
    private static Task Case(string name, Action action) => Case(name, () => { action(); return Task.CompletedTask; });
    private static async Task Throws<T>(Func<Task> action) where T : Exception { try { await action(); } catch (T) { return; } throw new Exception("Erwarteter Fehler fehlt: " + typeof(T).Name); }
    private static string Folder(string name) { var p = Path.Combine(Root, name); Directory.CreateDirectory(p); return p; }

    [STAThread]
    public static int Main(string[] args)
    {
        string mode = args.FirstOrDefault() ?? "--test";
        if (mode is not ("--test" or "--ui" or "--capture" or "--inspect-apks") || args.Length > 2 || (mode is "--capture" or "--inspect-apks" && args.Length != 2))
            throw new ArgumentException("Aufruf: --test [neuer Prüfpfad], --ui [neuer Prüfpfad], --capture <neue PNG-Datei> oder --inspect-apks <vorhandener Ordner>.");
        if (mode == "--inspect-apks")
        {
            foreach (var apk in Directory.GetFiles(Path.GetFullPath(args[1]), "*.apk", SearchOption.AllDirectories))
            {
                var info = AndroidManifestReader.Read(apk);
                Check(!string.IsNullOrWhiteSpace(info.Package) && !string.IsNullOrWhiteSpace(info.Version), "Unlesbare Release-APK: " + apk);
                Console.WriteLine(Path.GetFileName(apk) + " · " + info.Package + " · " + info.Version);
            }
            return 0;
        }
        Root = Path.GetFullPath(args.Length == 2 && mode != "--capture" ? args[1] : Path.Combine(Path.GetTempPath(), "UpdateChecker.Tests", Guid.NewGuid().ToString("N")));
        if (Path.Exists(Root)) throw new IOException("Für synthetische Tests einen neuen Ordner wählen; vorhandene Daten bleiben erhalten.");
        Directory.CreateDirectory(Root);
        try
        {
            if (args.FirstOrDefault() == "--ui") { ShowUi(); return 0; }
            var app = UiVerification.CreateApplication();
            try
            {
                if (mode == "--capture") { UiVerification.Capture(app, Root, Path.GetFullPath(args[1])); return 0; }
                foreach (var name in ThemeTests.Run(app, Folder("layout-profile"))) { Passed.Add(name); Console.WriteLine("PASS " + name); }
                UiVerification.Await(Run());
                foreach (var name in UiVerification.Run(Root)) { Passed.Add(name); Console.WriteLine("PASS " + name); }
            }
            finally { app.Shutdown(); }
            Console.WriteLine($"{Passed.Count} Funktionstests bestanden."); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { WorkingFiles.Recycle(Root, Path.GetDirectoryName(Root)); }
    }

    private static async Task Run()
    {
        foreach (var (left, right, expected) in new (string?, string?, int?)[] {
            ("1.10", "1.9", 1), ("1.0", "1.0.0.0", 0), ("v2.5.1", "2.5", 1), ("1.0-beta", "1.0", -1),
            ("1.0-beta.2", "1.0-beta.10", -1), ("1.0-rc.1", "1.0-beta", 1), ("1.0+build7", "1.0+build9", 0),
            ("1.0.999999999999999999999", "1.0.2", 1), (null, "1.0", null), ("unbekannt", "1.0", null), ("", "", null), ("1.9", "2.0", -1) })
            await Case($"Versionsvergleich {left ?? "null"} / {right ?? "null"}", () => Check(VersionService.Compare(left, right) is var result && (result is null ? expected is null : Math.Sign(result.Value) == expected), "Versionsvergleich falsch"));

        var windowsApps = new[] { Fixtures.WindowsApp(), Fixtures.WindowsApp("Neu", "1.0"), Fixtures.WindowsApp("Fehlend", "1.0") };
        var rows = Fixtures.Comparison().CompareWindows(windowsApps, "Solvex");
        await Case("Windows verwendet Solvex-Version", () => Check(rows.Single(x => x.Name == "Demo").AvailableVersion == "2.0", "Falsche Store-Version"));
        await Case("Windows meldet Update", () => Check(rows.Single(x => x.Name == "Demo").Status == "Update verfügbar", "Update fehlt"));
        await Case("Windows ignoriert gleiche Namen mit fremdem Publisher", () => Check(rows.Single(x => x.Name == "Fehlend").Status == "Nicht installiert" && rows.All(x => x.Name != "Google Chrome"), "Fremder Publisher wurde zugeordnet"));
        await Case("Windows meldet nicht installierte Solvex-App", () => Check(rows.Any(x => x.Name == "Neu" && x.Status == "Nicht installiert"), "Neue Anwendung fehlt"));
        await Case("Windows-Filter schließt fremde Katalog-Publisher aus", () => Check(Fixtures.Comparison().CompareWindows([Fixtures.WindowsApp("Fremd", "1.0", "jemand", "Andere")], "Solvex").Count == 0, "Fremder Katalog-Publisher wurde angezeigt"));
        await Case("Windows erkennt aktuelle Solvex-Version", () => Check(Fixtures.Comparison().CompareWindows([Fixtures.WindowsApp("Demo", "1.0")], "Solvex").Single().Status == "Aktuell", "Status falsch"));
        await Case("Windows erkennt lokal neuere Version", () => Check(Fixtures.Comparison().CompareWindows([Fixtures.WindowsApp("Demo", "0.9")], "Solvex").Single().Status == "Lokal neuer", "Status falsch"));

        var android = Folder("android");
        var binary = Fixtures.Package(android, "Demo/App/Demo_1.0_APP.apk", "org.example.demo", "1.5");
        Fixtures.Package(android, "Demo/App/Demo_1.2_APP.apk", "org.example.demo", "1.8");
        Fixtures.Package(android, "Demo/Watch/Demo_2.0_WATCH.apk", "org.example.demo", "2.0");
        var manifest = AndroidManifestReader.Read(binary);
        var xmlPath = Path.Combine(Folder("xml"), "xml.apk");
        using (var zip = System.IO.Compression.ZipFile.Open(xmlPath, System.IO.Compression.ZipArchiveMode.Create))
        using (var writer = new StreamWriter(zip.CreateEntry("AndroidManifest.xml").Open()))
            writer.Write("<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\" package=\"org.example.xml\" android:versionName=\"3.2\" android:versionCode=\"9\" />");
        await Case("Lesbares XML-Manifest", () => Check(AndroidManifestReader.Read(xmlPath).Version == "3.2", "XML nicht gelesen"));
        var broken = Path.Combine(Folder("broken"), "broken.apk");
        using (var zip = System.IO.Compression.ZipFile.Open(broken, System.IO.Compression.ZipArchiveMode.Create))
        using (var stream = zip.CreateEntry("AndroidManifest.xml").Open())
            stream.Write(new byte[] { 3, 0, 8, 0, 16, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0 });
        await Case("Nullgroßer Android-Block wird abgewiesen statt Endlosschleife", () => Throws<InvalidDataException>(() => Task.Run(() => AndroidManifestReader.Read(broken))));
        await Case("Binäres Android-Manifest Paket", () => Check(manifest.Package == "org.example.demo", "Paket fehlt"));
        await Case("Binäres Android-Manifest Version vor Dateiname", () => Check(manifest.Version == "1.5", "Version falsch"));
        await Case("Binäres Android-Manifest Build", () => Check(manifest.Build == "21", "Build fehlt"));
        var result = new ComparisonService().CompareAndroid(android, [Fixtures.App()], "Solvex");
        await Case("Android wählt höchste Manifestversion", () => Check(result.Single(x => x.Variant == "APP").InstalledVersion == "1.8", "Ältere APK gewählt"));
        await Case("Android trennt App und Watch", () => Check(result.Count == 2 && result.Single(x => x.Variant == "WATCH").AvailableVersion == "3.0", "Varianten vermischt"));
        await Case("Android meldet beide Updates", () => Check(result.All(x => x.Status == "Update verfügbar"), "Update fehlt"));
        var differentWatch = Folder("android-watch-id"); Fixtures.Package(differentWatch, "Demo/Watch/Demo_2.0_WATCH.apk", "org.example.demo.watch", "2.0");
        await Case("Eigenständiger Watch-Paketname wird zugeordnet", () => Check(new ComparisonService().CompareAndroid(differentWatch, [new SolvexApp { Id = "org.example.demo", WatchId = "org.example.demo.watch", Name = "Demo", Version = "2.0", WatchVersion = "3.0" }], "").Single(x => x.Variant == "WATCH").Status == "Update verfügbar", "Watch-Paket nicht erkannt"));
        var appOnly = Folder("android-app-only"); Fixtures.Package(appOnly, "Demo/App/Demo_2.0_APP.apk");
        var appRows = new ComparisonService().CompareAndroid(appOnly, [Fixtures.App()], "");
        await Case("Fehlende Watch-Datei trotz vorhandener App", () => Check(appRows.Any(x => x.Variant == "WATCH" && x.Status == "Datei fehlt"), "Watch fehlt nicht"));
        await Case("Dateinamenversion als Rückfall", () => Check(appRows.Single(x => x.Variant == "APP").Status == "Aktuell", "Rückfall fehlt"));
        await Case("Publisher-ID-Filter ohne Groß-/Kleinschreibung", () => Check(new ComparisonService().CompareAndroid(Folder("leer"), [Fixtures.App()], "sOlVeX").Count == 2, "Filter falsch"));
        await Case("Publisher-ID-Filter schließt fremde Einträge aus", () => Check(new ComparisonService().CompareAndroid(Folder("leer2"), [Fixtures.App(publisherId: "Andere")], "Solvex").Count == 0, "Filter ignoriert"));
        await Case("Bekanntes Paket wird nicht fremder gleichnamiger App zugeordnet", () => Check(new ComparisonService().CompareAndroid(android, [Fixtures.App(id: "org.other.demo")], "").Any(x => x.Status == "Nicht im Solvex Store"), "Falsche Paketzuordnung"));
        var ambiguous = new ComparisonService().CompareAndroid(appOnly, [Fixtures.App(), Fixtures.App(id: "org.other.demo")], "");
        await Case("Mehrdeutige Namen werden nicht willkürlich zugeordnet", () => Check(ambiguous.Any(x => x.Status == "Nicht im Solvex Store"), "Mehrdeutigkeit ignoriert"));
        var unknownWatch = new ComparisonService().CompareAndroid(android, [Fixtures.App(watch: null)], "");
        await Case("Unbekannte Watch-Version verwendet nicht die App-Version", () => Check(unknownWatch.Single(x => x.Variant == "WATCH").Status == "Version unbekannt", "App-Version für Watch benutzt"));
        await Case("Ungültiger Android-Ordner", () => Throws<DirectoryNotFoundException>(() => Task.Run(() => new ComparisonService().CompareAndroid("", [], ""))));

        var row = new UpdateEntry { Name = "Maßnahmenheft", Detail = "Alex", Platform = "Android", Status = "Update verfügbar" };
        foreach (var (platform, status, search, expected) in new[] { ("Alle Plattformen", "Alle Status", "", true), ("Windows", "Alle Status", "", false), ("Android", "Update verfügbar", "maß", true), ("Android", "Aktuell", "", false), ("Android", "Alle Status", " alex ", true), ("Android", "Alle Status", "xyz", false) })
            await Case($"Ergebnisfilter {platform}/{status}/{search}", () => Check(EntryFilter.Matches(row, platform, status, search) == expected, "Filter falsch"));
        await Case("Fehlende Datei fasst Windows-Status zusammen", () => Check(EntryFilter.Matches(new UpdateEntry { Platform = "Windows", Status = "Installationsdatei fehlt" }, "Windows", "Datei fehlt", ""), "Windows fehlt"));

        var settingsPath = Folder("settings"); var settings = new SettingsService(settingsPath);
        await Case("Android-Standardpfad Documents/Releases/Android", () => Check(new AppSettings().AndroidFolder == Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Releases", "Android"), "Standardpfad falsch"));
        await Case("Publisher-ID-Standardwert Solvex", () => Check(new AppSettings().PublisherIdFilter == "Solvex", "Publisher-ID falsch"));
        settings.Save(new AppSettings { AndroidFolder = "D:\\Pakete", AutoCheck = false });
        await Case("Einstellungen speichern und laden", () => Check(settings.Load().AndroidFolder == "D:\\Pakete" && !settings.Load().AutoCheck, "Einstellungen verloren"));
        settings.SaveRefreshToken("synthetic-dpapi-secret");
        await Case("DPAPI-Rundlauf", () => Check(settings.LoadRefreshToken() == "synthetic-dpapi-secret", "Token verloren"));
        await Case("Token liegt nicht im Klartext vor", () => Check(!System.Text.Encoding.UTF8.GetString(System.IO.File.ReadAllBytes(Path.Combine(settingsPath, "solvex.token"))).Contains("synthetic-dpapi-secret"), "Token unverschlüsselt"));
        await Case("Einstellungsdatei enthält keine Tokens", () => Check(!System.IO.File.ReadAllText(Path.Combine(settingsPath, "settings.json")).Contains("synthetic-dpapi-secret"), "Token in JSON"));
        settings.ClearRefreshToken();
        await Case("Abmeldung entfernt gespeichertes Token", () => Check(settings.LoadRefreshToken() is null, "Token bleibt"));
        System.IO.File.WriteAllText(Path.Combine(settingsPath, "solvex.token"), "kaputt");
        await Case("Beschädigtes Token wird sicher behandelt", () => Check(settings.LoadRefreshToken() is null, "Defektes Token akzeptiert")); settings.ClearRefreshToken();
        System.IO.File.WriteAllText(Path.Combine(settingsPath, "settings.json"), "kaputt");
        await Case("Beschädigte Einstellungen stürzen nicht ab", () => Check(settings.Load().RememberLogin, "Standardwerte fehlen"));
        await AuthCases();
    }

    private static async Task AuthCases()
    {
        var settings = new SettingsService(Folder("auth"));
        var handler = new FakeHttp((request, _) => FakeHttp.Json(request.RequestUri!.Host switch { "identitytoolkit.googleapis.com" => Fixtures.Login, "securetoken.googleapis.com" => Fixtures.Refresh, _ => request.RequestUri.AbsolutePath.EndsWith("/windowsApps") ? Fixtures.WindowsPage() : Fixtures.Page() }));
        using var http = new HttpClient(handler); var service = new SolvexService(settings, http);
        await service.SignInAsync("qa@example.invalid", "synthetic-password", true);
        await Case("Anmeldung speichert nur geschütztes Refresh-Token", () => Check(settings.LoadRefreshToken() == "synthetic-refresh", "Login fehlt"));
        var apps = await service.GetAppsAsync();
        await Case("Solvex liest Paket, Version und Publisher-ID", () => Check(apps.Single().Id == "org.example.demo" && apps.Single().Version == "2.0" && apps.Single().WatchVersion == "3.0" && apps.Single().PublisherId == "Solvex", "Store-Abgleich falsch"));
        var windowsApps = await service.GetWindowsAppsAsync();
        await Case("Solvex liest Windows-App, Version, Publisher-ID und Archivpfad", () => Check(windowsApps.Single().Name == "Demo" && windowsApps.Single().Version == "2.0" && windowsApps.Single().PublisherId == "Solvex" && windowsApps.Single().ArchiveUrl.EndsWith("Demo.zip"), "Windows-Katalog falsch gelesen"));
        service.SignOut();
        await Case("Abmeldung sperrt nachfolgenden Storeabruf", () => Throws<InvalidOperationException>(() => service.GetAppsAsync()));
        settings.SaveRefreshToken("synthetic-old");
        await Case("Gespeicherte Anmeldung erneuert Token", async () => { Check(await service.HasSavedLoginAsync(), "Wiederanmeldung fehlt"); Check(settings.LoadRefreshToken() == "synthetic-rotated-refresh", "Rotation fehlt"); });

        var pages = 0; var refreshes = 0;
        using var paged = new HttpClient(new FakeHttp((request, _) => {
            if (request.RequestUri!.Host == "identitytoolkit.googleapis.com") return FakeHttp.Json(Fixtures.Login);
            if (request.RequestUri.Host == "securetoken.googleapis.com") { refreshes++; return FakeHttp.Json(Fixtures.Refresh); }
            if (++pages == 1) return FakeHttp.Json("{\"error\":\"synthetic-private-body\"}", HttpStatusCode.Unauthorized);
            return FakeHttp.Json(Fixtures.Page(pages == 2 ? "Erste" : "Zweite", pages == 2 ? "next token/+" : null));
        }));
        var session = new SolvexService(settings, paged); await session.SignInAsync("qa@example.invalid", "synthetic-password", false);
        var both = await session.GetAppsAsync();
        await Case("401 erneuert Sitzung genau einmal", () => Check(refreshes == 1, "Token nicht erneuert"));
        await Case("Store-Paginierung erhält alle Seiten", () => Check(both.Count == 2 && pages == 3, "Seiten fehlen"));
        await Case("Nicht merken bleibt auch nach Tokenrotation sitzungsgebunden", () => Check(settings.LoadRefreshToken() is null, "Sitzungstoken gespeichert"));
        session.SetRememberLogin(true);
        await Case("Anmeldung nachträglich merken", () => Check(settings.LoadRefreshToken() == "synthetic-rotated-refresh", "Speichern fehlt"));
        session.SetRememberLogin(false);
        await Case("Speichern nachträglich deaktivieren", () => Check(settings.LoadRefreshToken() is null, "Token nicht entfernt"));
        using var failed = new HttpClient(new FakeHttp((request, _) => request.RequestUri!.Host == "identitytoolkit.googleapis.com" ? FakeHttp.Json(Fixtures.Login) : FakeHttp.Json("synthetic-private-body", HttpStatusCode.Forbidden)));
        var denial = new SolvexService(settings, failed); await denial.SignInAsync("qa@example.invalid", "synthetic-password", false);
        await Case("Storefehler gibt keine Antwortinhalte aus", async () => { try { await denial.GetAppsAsync(); } catch (InvalidOperationException e) { Check(!e.Message.Contains("synthetic-private-body") && e.Message.Contains("403"), "Private Antwort offengelegt"); return; } throw new Exception("Fehler fehlt"); });
        using var rejected = new HttpClient(new FakeHttp((_, _) => FakeHttp.Json("{\"error\":{\"message\":\"INVALID_LOGIN_CREDENTIALS\"}}", HttpStatusCode.BadRequest)));
        await Case("Falsches Passwort zeigt verständliche Meldung", async () => { try { await new SolvexService(settings, rejected).SignInAsync("qa@example.invalid", "synthetic-wrong"); } catch (InvalidOperationException e) { Check(e.Message == "E-Mail oder Passwort stimmt nicht.", "Meldung falsch"); return; } throw new Exception("Loginfehler fehlt"); });
        var calls = 0;
        using var expired = new HttpClient(new FakeHttp((request, _) => { if (request.RequestUri!.Host == "identitytoolkit.googleapis.com") return FakeHttp.Json(Fixtures.Login.Replace("3600", "0")); if (request.RequestUri.Host == "securetoken.googleapis.com") { calls++; return FakeHttp.Json(Fixtures.Refresh); } return FakeHttp.Json(Fixtures.Page()); }));
        var timed = new SolvexService(settings, expired); await timed.SignInAsync("qa@example.invalid", "synthetic-password", false); await timed.GetAppsAsync();
        await Case("Zeitlich abgelaufenes Token wird vor Storeabruf erneuert", () => Check(calls == 1, "Ablauf ignoriert"));
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Case("Storeabruf lässt sich abbrechen", () => Throws<OperationCanceledException>(() => timed.GetAppsAsync(cancelled.Token)));
    }

    private static void ShowUi()
    {
        var android = Folder("Android");
        Fixtures.Package(android, "Demo/App/Demo_1.0_APP.apk", "org.example.demo", "1.0");
        var settings = new SettingsService(Folder("profile"));
        settings.Save(new AppSettings { AndroidFolder = android, AutoCheck = false, RememberLogin = false, SolvexEmail = "qa@example.invalid", PublisherIdFilter = "Solvex" });
        using var http = new HttpClient(new FakeHttp((request, _) => FakeHttp.Json(request.RequestUri!.Host switch { "identitytoolkit.googleapis.com" => Fixtures.Login, "securetoken.googleapis.com" => Fixtures.Refresh, _ => request.RequestUri.AbsolutePath.EndsWith("/windowsApps") ? Fixtures.WindowsPage() : Fixtures.Page() })));
        var app = UiVerification.CreateApplication();
        app.ShutdownMode = System.Windows.ShutdownMode.OnLastWindowClose;
        app.Run(new MainWindow(settings, new SolvexService(settings, http), Fixtures.Comparison()));
    }
}
