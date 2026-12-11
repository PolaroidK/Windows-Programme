using Brieftaube.Core.Delivery;
using Brieftaube.Core.Sync;
using Xunit;

namespace Brieftaube.Tests;

/// <summary>Geprüfte, atomare Ablage: Digest, Konflikte, halbe Downloads, vorhandene Dateien.</summary>
public sealed class AblageTests
{
    private static (Harness Harness, FakeRelease Release) Single(string name = "Werkzeug-1.0.msi", string content = "inhalt")
    {
        var harness = new Harness();
        var repository = harness.Server.AddRepository("Werkzeug");
        var release = harness.Server.AddRelease(repository, "v1.0", "Werkzeug 1.0", (name, Harness.Bytes(content)));
        return (harness, release);
    }

    [Fact]
    [Trait("Category", "Funktion:ablage")]
    public async Task VorhandeneGleicheDateiWirdErkanntOhneDownload()
    {
        var (harness, _) = Single();
        using (harness)
        {
            Directory.CreateDirectory(harness.InRoot("Windows", "Werkzeug"));
            File.WriteAllText(harness.InRoot("Windows", "Werkzeug", "Werkzeug-1.0.msi"), "inhalt");

            var report = await harness.RunAsync();

            Assert.Equal(0, harness.Server.Downloads);
            var product = Assert.Single(report.Products);
            Assert.Equal(StatusLevel.Ok, product.Level);
            Assert.Equal("1.0", product.StoredVersion);
        }
    }

    [Fact]
    [Trait("Category", "Funktion:ablage")]
    public async Task AbweichendeDateiWirdNieUeberschrieben()
    {
        var (harness, _) = Single();
        using (harness)
        {
            var target = harness.InRoot("Windows", "Werkzeug", "Werkzeug-1.0.msi");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, "eigene Fassung");

            var report = await harness.RunAsync();

            Assert.Equal("eigene Fassung", File.ReadAllText(target));
            var product = Assert.Single(report.Products);
            Assert.Equal(StatusLevel.Attention, product.Level);
            Assert.Contains("nicht überschrieben", product.Status, StringComparison.Ordinal);
            Assert.Null(product.StoredVersion);
        }
    }

    [Fact]
    [Trait("Category", "Funktion:ablage")]
    public async Task VeralteteReleaseDateiWirdErsetzt()
    {
        var harness = new Harness();
        using (harness)
        {
            var repository = harness.Server.AddRepository("Werkzeug");
            harness.Server.AddRelease(repository, "v1.0", "Werkzeug 1.0", ("Werkzeug.msi", Harness.Bytes("alt")));
            harness.Server.AddRelease(repository, "v1.1", "Werkzeug 1.1", ("Werkzeug.msi", Harness.Bytes("neu")));
            var target = harness.InRoot("Windows", "Werkzeug", "Werkzeug.msi");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, "alt");

            var report = await harness.RunAsync();

            Assert.Equal("neu", File.ReadAllText(target));
            var product = Assert.Single(report.Products);
            Assert.Equal(StatusLevel.New, product.Level);
            Assert.Equal("1.1", product.StoredVersion);
        }
    }

    [Fact]
    [Trait("Category", "Funktion:ablage")]
    public async Task ManipulierterDownloadWirdVerworfen()
    {
        var (harness, release) = Single();
        using (harness)
        {
            harness.Server.TamperedAssets.Add(release.Assets[0].Id);

            var report = await harness.RunAsync();

            var product = Assert.Single(report.Products);
            Assert.Equal(StatusLevel.Error, product.Level);
            var folder = harness.InRoot("Windows", "Werkzeug");
            Assert.Empty(Directory.Exists(folder) ? Directory.GetFiles(folder) : []);
        }
    }

    [Fact]
    [Trait("Category", "Funktion:ablage")]
    public async Task OhnePruefsummeWirdNichtsAbgelegt()
    {
        using var harness = new Harness();
        var repository = harness.Server.AddRepository("Alt");
        var release = harness.Server.AddRelease(repository, "v1.0", "Alt 1.0");
        release.Assets.Add(harness.Server.NewAsset("Alt-1.0.exe", Harness.Bytes("x"), withDigest: false));

        var report = await harness.RunAsync();

        Assert.Equal(0, harness.Server.Downloads);
        Assert.Equal(StatusLevel.Attention, Assert.Single(report.Products).Level);
        Assert.False(File.Exists(harness.InRoot("Windows", "Alt", "Alt-1.0.exe")));
    }

    [Fact]
    [Trait("Category", "Funktion:ablage")]
    public async Task HalbeDownloadsEinesAbgebrochenenLaufsWerdenEntfernt()
    {
        var (harness, _) = Single();
        using (harness)
        {
            var folder = harness.InRoot("Windows", "Werkzeug");
            Directory.CreateDirectory(folder);
            var stale = Path.Combine(folder, ".Werkzeug-1.0.msi.abc" + AssetPlacer.PartialSuffix);
            File.WriteAllText(stale, "halb");

            await harness.RunAsync();

            Assert.False(File.Exists(stale));
            Assert.Equal(["Werkzeug-1.0.msi"], Directory.GetFiles(folder).Select(Path.GetFileName));
        }
    }

    [Fact]
    [Trait("Category", "Funktion:ablage")]
    public async Task ZielordnerIstWaehlbarUndUnsichereNamenWerdenAbgelehnt()
    {
        var (harness, release) = Single();
        using (harness)
        {
            release.Assets.Add(harness.Server.NewAsset("..\\boese.exe", Harness.Bytes("x")));
            harness.Settings.ReleaseRoot = Path.Combine(harness.Root, "Andere Ablage");

            var report = await harness.RunAsync();

            Assert.True(File.Exists(Path.Combine(harness.Root, "Andere Ablage", "Windows", "Werkzeug", "Werkzeug-1.0.msi")));
            Assert.Contains(Assert.Single(report.Products).Hints, hint => hint.Contains("Unzulässiger Dateiname", StringComparison.Ordinal));
            Assert.False(File.Exists(Path.Combine(harness.Root, "Andere Ablage", "Windows", "boese.exe")));
        }
    }

    [Fact]
    [Trait("Category", "Funktion:ablage")]
    public async Task AndroidOhneReleaseJsonLandetSichtbarImAppOrdner()
    {
        using var harness = new Harness();
        var repository = harness.Server.AddRepository("Radio");
        harness.Server.AddRelease(repository, "v1.0", "Radio 1.0", ("Radio_1.0_APP.apk", Harness.Bytes("a")), ("Radio_1.0_TV.apk", Harness.Bytes("b")));

        var report = await harness.RunAsync();

        Assert.True(File.Exists(harness.InRoot("Android", "Radio", "App", "Radio_1.0_APP.apk")));
        Assert.True(File.Exists(harness.InRoot("Android", "Radio", "App", "Radio_1.0_TV.apk")));
        Assert.Contains(Assert.Single(report.Products).Hints, hint => hint.Contains("signing/release.json fehlt", StringComparison.Ordinal));
    }

    /// <summary>Erster Lauf legt 1.0 ab; danach wird 1.0 auf GitHub gelöscht (wie nach jedem Release) und 1.1 veröffentlicht.</summary>
    private static async Task<(Harness Harness, FakeRepository Repository)> NachVorgaengerLoeschung(string alt, string neu, string altInhalt = "alt", string neuInhalt = "neu")
    {
        var harness = new Harness();
        var repository = harness.Server.AddRepository("Werkzeug");
        var first = harness.Server.AddRelease(repository, "v1.0", "Werkzeug 1.0", (alt, Harness.Bytes(altInhalt)));
        await harness.RunAsync();
        // Neustart: das Ablagebuch muss aus der Datei kommen, nicht aus dem Speicher.
        harness.Restart();
        repository.Releases.Remove(first);
        harness.Server.AddRelease(repository, "v1.1", "Werkzeug 1.1", (neu, Harness.Bytes(neuInhalt)));
        return (harness, repository);
    }

    [Fact]
    [Trait("Category", "Funktion:ablage")]
    public async Task EigeneAeltereFassungMitVersionImNamenWirdEntfernt()
    {
        var (harness, _) = await NachVorgaengerLoeschung("Werkzeug-1.0.msi", "Werkzeug-1.1.msi");
        using (harness)
        {
            var fremd = harness.InRoot("Windows", "Werkzeug", "Notiz.txt");
            File.WriteAllText(fremd, "eigene Notiz");

            var report = await harness.RunAsync();

            Assert.False(File.Exists(harness.InRoot("Windows", "Werkzeug", "Werkzeug-1.0.msi")));
            Assert.Equal("neu", File.ReadAllText(harness.InRoot("Windows", "Werkzeug", "Werkzeug-1.1.msi")));
            Assert.Equal("eigene Notiz", File.ReadAllText(fremd));
            var product = Assert.Single(report.Products);
            Assert.Equal(StatusLevel.New, product.Level);
            Assert.Contains("ältere Fassung entfernt: Werkzeug-1.0.msi", product.Status, StringComparison.Ordinal);
            Assert.Equal("1.1", product.StoredVersion);
        }
    }

    [Fact]
    [Trait("Category", "Funktion:ablage")]
    public async Task EigeneDateiGleichenNamensWirdOhneVorgaengerReleaseErsetzt()
    {
        var (harness, _) = await NachVorgaengerLoeschung("Werkzeug.js", "Werkzeug.js");
        using (harness)
        {
            var report = await harness.RunAsync();

            Assert.Equal("neu", File.ReadAllText(harness.InRoot("Browser", "Werkzeug", "Werkzeug.js")));
            var product = Assert.Single(report.Products);
            Assert.Equal(StatusLevel.New, product.Level);
            Assert.Equal("1.1", product.StoredVersion);
        }
    }

    [Fact]
    [Trait("Category", "Funktion:ablage")]
    public async Task VeraenderteEigeneAeltereFassungBleibtMitHinweis()
    {
        var (harness, _) = await NachVorgaengerLoeschung("Werkzeug-1.0.msi", "Werkzeug-1.1.msi");
        using (harness)
        {
            var alt = harness.InRoot("Windows", "Werkzeug", "Werkzeug-1.0.msi");
            File.WriteAllText(alt, "von Hand geändert");

            var report = await harness.RunAsync();

            Assert.Equal("von Hand geändert", File.ReadAllText(alt));
            var product = Assert.Single(report.Products);
            Assert.Contains(product.Hints, hint => hint.Contains("verändert und bleibt liegen", StringComparison.Ordinal));
            Assert.Equal("1.1", product.StoredVersion);
        }
    }

    [Fact]
    [Trait("Category", "Funktion:ablage")]
    public async Task FremdeDateiOhneBuchBleibtKonflikt()
    {
        var harness = new Harness();
        using (harness)
        {
            var repository = harness.Server.AddRepository("Werkzeug");
            harness.Server.AddRelease(repository, "v1.1", "Werkzeug 1.1", ("Werkzeug.msi", Harness.Bytes("neu")));
            var target = harness.InRoot("Windows", "Werkzeug", "Werkzeug.msi");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, "nicht von Brieftaube");

            var report = await harness.RunAsync();

            Assert.Equal("nicht von Brieftaube", File.ReadAllText(target));
            Assert.Equal(StatusLevel.Attention, Assert.Single(report.Products).Level);
        }
    }
}
