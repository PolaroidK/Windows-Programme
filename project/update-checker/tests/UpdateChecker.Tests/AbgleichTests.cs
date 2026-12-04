using System.IO;
using System.IO.Compression;
using UpdateChecker.Services;
using Xunit;

namespace UpdateChecker.Tests;

/// <summary>Stufe 3, Einheit abgleich: Versionsvergleich, Windows-Katalog und Android-Pakete.</summary>
public sealed class AbgleichTests : IDisposable
{
    private readonly TestOrdner _ordner = new();

    [Theory(DisplayName = "Versionsvergleich ordnet Segmente, Vorabversionen und ungültige Angaben richtig ein")]
    [Trait("Category", "Funktion:abgleich")]
    [InlineData("1.10", "1.9", 1)]
    [InlineData("1.0", "1.0.0.0", 0)]
    [InlineData("v2.5.1", "2.5", 1)]
    [InlineData("1.0-beta", "1.0", -1)]
    [InlineData("1.0-beta.2", "1.0-beta.10", -1)]
    [InlineData("1.0-rc.1", "1.0-beta", 1)]
    [InlineData("1.0+build7", "1.0+build9", 0)]
    [InlineData("1.0.999999999999999999999", "1.0.2", 1)]
    [InlineData(null, "1.0", null)]
    [InlineData("unbekannt", "1.0", null)]
    public void VergleichtVersionen(string? left, string? right, int? expected)
    {
        var result = VersionService.Compare(left, right);
        Assert.Equal(expected, result is null ? null : Math.Sign(result.Value));
    }

    [Theory(DisplayName = "Windows-Abgleich meldet den Status gegenüber der Solvex-Version")]
    [Trait("Category", "Funktion:abgleich")]
    [InlineData("2.0", "Update verfügbar")]
    [InlineData("1.0", "Aktuell")]
    [InlineData("0.9", "Lokal neuer")]
    public void WindowsStatus(string catalogVersion, string expected)
    {
        var row = Fixtures.Comparison().CompareWindows([Fixtures.WindowsApp("Demo", catalogVersion)], "Solvex").Single();
        Assert.Equal(catalogVersion, row.AvailableVersion);
        Assert.Equal(expected, row.Status);
    }

    [Fact(DisplayName = "Windows-Abgleich ordnet nur Einträge des passenden Publishers zu")]
    [Trait("Category", "Funktion:abgleich")]
    public void WindowsNurPassenderPublisher()
    {
        var rows = Fixtures.Comparison().CompareWindows([Fixtures.WindowsApp("Neu", "1.0"), Fixtures.WindowsApp("Fehlend", "1.0")], "Solvex");
        Assert.Equal("Nicht installiert", rows.Single(x => x.Name == "Neu").Status);
        Assert.Equal("Nicht installiert", rows.Single(x => x.Name == "Fehlend").Status);
        Assert.DoesNotContain(rows, x => x.Name == "Google Chrome");
        Assert.Empty(Fixtures.Comparison().CompareWindows([Fixtures.WindowsApp("Fremd", "1.0", "jemand", "Andere")], "Solvex"));
    }

    [Fact(DisplayName = "APK-Manifeste werden binär und als XML gelesen; ein defekter Block wird abgewiesen statt endlos gelesen")]
    [Trait("Category", "Funktion:abgleich")]
    public void LiestManifeste()
    {
        var binary = AndroidManifestReader.Read(Fixtures.Package(_ordner.Root, "binaer.apk", "org.example.demo", "1.5"));
        Assert.Equal(("org.example.demo", "1.5", "21"), (binary.Package, binary.Version, binary.Build));

        var xml = Path.Combine(_ordner.Root, "xml.apk");
        using (var zip = ZipFile.Open(xml, ZipArchiveMode.Create))
        using (var writer = new StreamWriter(zip.CreateEntry("AndroidManifest.xml").Open()))
            writer.Write("<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\" package=\"org.example.xml\" android:versionName=\"3.2\" android:versionCode=\"9\" />");
        Assert.Equal("3.2", AndroidManifestReader.Read(xml).Version);

        var broken = Path.Combine(_ordner.Root, "defekt.apk");
        using (var zip = ZipFile.Open(broken, ZipArchiveMode.Create))
        using (var stream = zip.CreateEntry("AndroidManifest.xml").Open())
            stream.Write([3, 0, 8, 0, 16, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0]);
        Assert.Throws<InvalidDataException>(() => AndroidManifestReader.Read(broken));
    }

    [Fact(DisplayName = "Android-Abgleich wählt die höchste Manifestversion und trennt App und Watch")]
    [Trait("Category", "Funktion:abgleich")]
    public void AndroidHoechsteVersionUndVarianten()
    {
        var android = Android();
        var rows = new ComparisonService().CompareAndroid(android, [Fixtures.App()], "Solvex");
        Assert.Equal(2, rows.Count);
        Assert.Equal("1.8", rows.Single(x => x.Variant == "APP").InstalledVersion);
        Assert.Equal("3.0", rows.Single(x => x.Variant == "WATCH").AvailableVersion);
        Assert.All(rows, x => Assert.Equal("Update verfügbar", x.Status));

        var separate = _ordner.Folder("eigene-watch");
        Fixtures.Package(separate, "Demo/Watch/Demo_2.0_WATCH.apk", "org.example.demo.watch", "2.0");
        var watch = new ComparisonService().CompareAndroid(separate, [new SolvexApp { Id = "org.example.demo", WatchId = "org.example.demo.watch", Name = "Demo", Version = "2.0", WatchVersion = "3.0" }], "");
        Assert.Equal("Update verfügbar", watch.Single(x => x.Variant == "WATCH").Status);

        var unknown = new ComparisonService().CompareAndroid(android, [Fixtures.App(watch: null)], "");
        Assert.Equal("Version unbekannt", unknown.Single(x => x.Variant == "WATCH").Status);
    }

    [Fact(DisplayName = "Ohne Manifest dient der Dateiname als Version; eine fehlende Watch-Datei wird gemeldet")]
    [Trait("Category", "Funktion:abgleich")]
    public void AndroidRueckfallUndFehlendeDatei()
    {
        var appOnly = _ordner.Folder("nur-app");
        Fixtures.Package(appOnly, "Demo/App/Demo_2.0_APP.apk");
        var rows = new ComparisonService().CompareAndroid(appOnly, [Fixtures.App()], "");
        Assert.Equal("Aktuell", rows.Single(x => x.Variant == "APP").Status);
        Assert.Contains(rows, x => x.Variant == "WATCH" && x.Status == "Datei fehlt");

        var ambiguous = new ComparisonService().CompareAndroid(appOnly, [Fixtures.App(), Fixtures.App(id: "org.other.demo")], "");
        Assert.Contains(ambiguous, x => x.Status == "Nicht im Solvex Store");
    }

    [Fact(DisplayName = "Android-Abgleich filtert den Publisher ohne Groß- und Kleinschreibung und ordnet fremde Pakete nicht zu")]
    [Trait("Category", "Funktion:abgleich")]
    public void AndroidPublisherUndFremdePakete()
    {
        var empty = _ordner.Folder("leer");
        Assert.Equal(2, new ComparisonService().CompareAndroid(empty, [Fixtures.App()], "sOlVeX").Count);
        Assert.Empty(new ComparisonService().CompareAndroid(empty, [Fixtures.App(publisherId: "Andere")], "Solvex"));
        Assert.Contains(new ComparisonService().CompareAndroid(Android(), [Fixtures.App(id: "org.other.demo")], ""), x => x.Status == "Nicht im Solvex Store");
        Assert.Throws<DirectoryNotFoundException>(() => new ComparisonService().CompareAndroid("", [], ""));
    }

    private string Android()
    {
        var android = Path.Combine(_ordner.Root, "android");
        if (Directory.Exists(android)) return android;
        Fixtures.Package(android, "Demo/App/Demo_1.0_APP.apk", "org.example.demo", "1.5");
        Fixtures.Package(android, "Demo/App/Demo_1.2_APP.apk", "org.example.demo", "1.8");
        Fixtures.Package(android, "Demo/Watch/Demo_2.0_WATCH.apk", "org.example.demo", "2.0");
        return android;
    }

    public void Dispose() => _ordner.Dispose();
}
