using Brieftaube.Core.Catalog;
using Brieftaube.Core.Delivery;
using Brieftaube.Core.GitHub;
using Brieftaube.Core.Sync;
using Xunit;

namespace Brieftaube.Tests;

/// <summary>Zuordnung nach Standard: Tag-Schema, neuestes Release, Produktname, Art und sichtbare Rückfälle.</summary>
public sealed class AbgleichTests
{
    private static GitHubRelease Release(string tag, string? title = null, bool draft = false, bool prerelease = false, int minutes = 0, params string[] assets) =>
        new(1, tag, title, draft, prerelease, draft ? null : DateTimeOffset.Parse("2026-11-01T10:00:00Z").AddMinutes(minutes),
            assets.Select((name, index) => new GitHubAsset(index, name, 1, null, "https://x/", "uploaded")).ToList());

    [Theory]
    [Trait("Category", "Funktion:abgleich")]
    [InlineData("md-readedit/v1.2", "md-readedit", "1.2", true)]
    [InlineData("mischwerk/v0.1.473", "mischwerk", "0.1.473", true)]
    [InlineData("v3.10", "", "3.10", true)]
    [InlineData("radio/1.4", "radio", "1.4", false)]
    [InlineData("release-7", "", null, false)]
    public void TagSchemaWirdErkannt(string tag, string area, string? version, bool standard)
    {
        var info = TagScheme.Parse(tag);
        Assert.Equal(area, info.Area);
        Assert.Equal(version, info.Version);
        Assert.Equal(standard, info.FollowsStandard);
    }

    [Fact]
    [Trait("Category", "Funktion:abgleich")]
    public void NeuestesReleaseNachVersionOhneEntwurfUndVorabversion()
    {
        var newest = ReleaseCatalog.SelectNewest("konto/repo",
        [
            Release("app/v1.9", minutes: 5),
            Release("app/v1.10", minutes: 1),
            Release("app/v2.0", draft: true),
            Release("app/v1.11", prerelease: true),
            Release("web/v0.3"),
        ]);
        Assert.Equal(["app/v1.10", "web/v0.3"], newest.Select(candidate => candidate.Release.TagName));
        Assert.All(newest, candidate => Assert.Empty(candidate.Hints));
        Assert.Equal("konto/repo#app", newest[0].Key);
    }

    [Fact]
    [Trait("Category", "Funktion:abgleich")]
    public void AbweichendeTagsWerdenNachDatumGewaehltUndBenannt()
    {
        var candidate = Assert.Single(ReleaseCatalog.SelectNewest("konto/einzel", [Release("build-3", minutes: 9), Release("build-12", minutes: 2)]));
        Assert.Equal("build-3", candidate.Release.TagName);
        Assert.Contains("folgt nicht dem Schema", Assert.Single(candidate.Hints), StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Category", "Funktion:abgleich")]
    [InlineData("MD ReadEdit 1.2", "1.2", "MD ReadEdit")]
    [InlineData("Bella Cucina v2.0", "2.0", "Bella Cucina")]
    [InlineData("Neues Release", "2.0", null)]
    [InlineData("1.2", "1.2", null)]
    public void ProduktnameAusDemTitel(string title, string version, string? expected) =>
        Assert.Equal(expected, ProductNaming.FromTitle(title, version));

    [Fact]
    [Trait("Category", "Funktion:abgleich")]
    public void RueckfallAufBereichsnamenWirdAlsHinweisSichtbar()
    {
        var candidate = ReleaseCatalog.SelectNewest("konto/repo", [Release("werkzeug/v1.0", "Werkzeug-Release")])[0];
        var hints = new List<string>();
        Assert.Equal("werkzeug", ProductNames.Resolve(candidate, null, hints));
        Assert.Contains("Produktname nicht ermittelbar", Assert.Single(hints), StringComparison.Ordinal);

        var single = ReleaseCatalog.SelectNewest("konto/Einzel-App", [Release("v1.0", "")])[0];
        Assert.Equal("Einzel-App", ProductNames.Resolve(single, null, []));
        Assert.Equal("Aus Datei", ProductNames.Resolve(single, "Aus Datei", []));
    }

    [Theory]
    [Trait("Category", "Funktion:abgleich")]
    [InlineData("App_1.0.apk", DeliveryKinds.Android, true)]
    [InlineData("Setup-1.0.EXE", DeliveryKinds.Windows, true)]
    [InlineData("Paket-1.0.msi", DeliveryKinds.Windows, true)]
    [InlineData("portable.zip", DeliveryKinds.Windows, true)]
    [InlineData("Extended_Forum.js", DeliveryKinds.Browser, true)]
    [InlineData("helfer.user.js", DeliveryKinds.Browser, true)]
    [InlineData("handbuch.pdf", DeliveryKinds.Other, false)]
    public void DateiartNachEndung(string name, string kind, bool known)
    {
        var result = DeliveryKinds.Classify(name);
        Assert.Equal(kind, result.Kind);
        Assert.Equal(known, result.Known);
        Assert.Equal(FileRole.Deliverable, result.Role);
    }

    [Theory]
    [Trait("Category", "Funktion:abgleich")]
    [InlineData("SHA256SUMS-1.0.txt")]
    [InlineData("setup.exe.sha256")]
    [InlineData("setup.exe.asc")]
    public void PruefsummenbeilagenWerdenNichtAbgelegt(string name) => Assert.Equal(FileRole.Ignored, DeliveryKinds.Classify(name).Role);

    [Fact]
    [Trait("Category", "Funktion:abgleich")]
    public void AblageverfahrenNachVertrag()
    {
        static IDeliveryStrategy For(params string[] assets) =>
            DeliveryKinds.Strategies.First(strategy => strategy.Matches(ReleaseCatalog.SelectNewest("k/r", [Release("quiz/v1.0", "Quiz 1.0", assets: assets)])[0]));
        Assert.IsType<UserAppPackageStrategy>(For("quiz-userapp.zip", "quiz-freigabe.json"));
        Assert.IsType<NoAssetsStrategy>(For());
        Assert.IsType<FileDeliveryStrategy>(For("quiz-userapp.zip"));
        Assert.IsType<FileDeliveryStrategy>(For("quiz-userapp.zip", "anderes-freigabe.json"));
        Assert.IsType<FileDeliveryStrategy>(For("Setup.exe"));
    }

    [Fact]
    [Trait("Category", "Funktion:abgleich")]
    public async Task AbgewaehlteRepositoriesWerdenNichtAbgefragtNeueAutomatischSchon()
    {
        using var harness = new Harness();
        GrundTests.Seed(harness.Server);
        harness.Settings.ExcludedRepositories.Add("testkonto/Knuddels");

        var report = await harness.RunAsync();

        Assert.DoesNotContain(report.Products, product => product.Repository == "testkonto/Knuddels");
        Assert.Equal(0, harness.Server.Count("/repos/testkonto/Knuddels/"));
        var neu = harness.Server.AddRepository("Zukunft");
        harness.Server.AddRelease(neu, "v1.0", "Zukunft 1.0", ("Zukunft-1.0.msi", Harness.Bytes("msi")));
        var next = await harness.RunAsync();
        Assert.Equal(StatusLevel.New, next.Products.Single(product => product.Repository == "testkonto/Zukunft").Level);
        Assert.True(File.Exists(harness.InRoot("Windows", "Zukunft", "Zukunft-1.0.msi")));
    }

    [Fact]
    [Trait("Category", "Funktion:abgleich")]
    public async Task EigenesNeuesReleaseErgibtAktualisierungshinweis()
    {
        using var harness = new Harness();
        var repository = harness.Server.AddRepository("Windows-Programme");
        harness.Server.AddRelease(repository, "brieftaube/v1.1", "Brieftaube 1.1", ("Brieftaube-1.1.msi", Harness.Bytes("msi")));

        var report = await harness.RunAsync();

        Assert.Contains("1.1", report.SelfUpdate, StringComparison.Ordinal);
        Assert.Null((await harness.RunAsync()).SelfUpdate);
    }
}
