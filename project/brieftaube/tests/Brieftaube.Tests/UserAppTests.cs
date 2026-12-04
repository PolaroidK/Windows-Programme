using System.IO.Compression;
using System.Text;
using Brieftaube.Core.Delivery;
using Brieftaube.Core.Sync;
using Xunit;

namespace Brieftaube.Tests;

/// <summary>UserApp-Vertrag: Paket und Freigabe prüfen, exakt entpacken, wie userapp-publish.cjs bereitstellen.</summary>
public sealed class UserAppTests
{
    private static readonly (string, string)[] Files = [("main.js", "app"), ("lib/helfer.js", "helfer")];

    private static Harness WithUserApp(string version = "1.2", long build = 7, byte[]? zip = null, byte[]? manifest = null, string tagVersion = "1.2")
    {
        var harness = new Harness();
        var repository = harness.Server.AddRepository("Knuddels");
        var (defaultZip, defaultManifest) = FakeGitHub.UserApp("Quiz", version, build, Files);
        harness.Server.AddRelease(repository, $"quiz/v{tagVersion}", $"Quiz {tagVersion}", ("quiz-userapp.zip", zip ?? defaultZip), ("quiz-freigabe.json", manifest ?? defaultManifest));
        return harness;
    }

    private static string ApprovalPath(Harness harness) => harness.InRoot(DeliveryKinds.KnuddelsUserApps, UserAppPublisher.ApprovalsFolder, "Quiz.json");

    [Fact]
    [Trait("Category", "Funktion:userapp")]
    public async Task AutomatischeFreigabeSchreibtStandUndFreigabeZuletzt()
    {
        using var harness = WithUserApp();
        harness.Settings.AutoApproveProducts.Add("testkonto/Knuddels#quiz");

        var report = await harness.RunAsync();

        var product = Assert.Single(report.Products);
        Assert.Equal(StatusLevel.New, product.Level);
        Assert.Equal("1.2", product.StoredVersion);
        Assert.Equal("helfer", File.ReadAllText(harness.InRoot(DeliveryKinds.KnuddelsUserApps, "Quiz", "lib", "helfer.js")));
        Assert.True(File.Exists(ApprovalPath(harness)));
        var root = harness.InRoot(DeliveryKinds.KnuddelsUserApps);
        Assert.Empty(Directory.GetDirectories(root, ".userapp-*"));
        Assert.Empty(Directory.GetFiles(Path.Combine(root, UserAppPublisher.ApprovalsFolder), "*.lock"));
    }

    [Fact]
    [Trait("Category", "Funktion:userapp")]
    public async Task ZusaetzlicheDateiImPaketWirdAbgelehnt()
    {
        var zip = Zip(("main.js", "app"), ("lib/helfer.js", "helfer"), ("extra.js", "x"));
        using var harness = WithUserApp(zip: zip);

        var report = await harness.RunAsync();

        var product = Assert.Single(report.Products);
        Assert.Equal(StatusLevel.Error, product.Level);
        Assert.Contains("zusätzliche Datei", product.Status, StringComparison.Ordinal);
        Assert.False(product.CanApprove);
    }

    [Theory]
    [Trait("Category", "Funktion:userapp")]
    [InlineData("../aussen.js")]
    [InlineData("/absolut.js")]
    [InlineData("ordner\\datei.js")]
    public async Task PfadeAusserhalbWerdenAbgelehnt(string path)
    {
        var zip = Zip(("main.js", "app"), (path, "helfer"));
        var manifest = Encoding.UTF8.GetString(FakeGitHub.ManifestBytes("Quiz", "1.2", 7, ("main.js", "app"), ("lib/helfer.js", "helfer"))).Replace("lib/helfer.js", path.Replace("\\", "\\\\"));
        using var harness = WithUserApp(zip: zip, manifest: Encoding.UTF8.GetBytes(manifest));

        var report = await harness.RunAsync();

        Assert.Equal(StatusLevel.Error, Assert.Single(report.Products).Level);
        Assert.False(File.Exists(Path.Combine(harness.Root, "aussen.js")));
        Assert.False(Directory.Exists(harness.InRoot(DeliveryKinds.KnuddelsUserApps, "Quiz")));
    }

    [Fact]
    [Trait("Category", "Funktion:userapp")]
    public async Task AbweichenderInhaltWirdAbgelehnt()
    {
        using var harness = WithUserApp(zip: Zip(("main.js", "anders"), ("lib/helfer.js", "helfer")));

        var report = await harness.RunAsync();

        Assert.Equal(StatusLevel.Error, Assert.Single(report.Products).Level);
    }

    [Fact]
    [Trait("Category", "Funktion:userapp")]
    public async Task VersionVonTagUndFreigabeMuessenPassen()
    {
        using var harness = WithUserApp(version: "1.3");

        var report = await harness.RunAsync();

        var product = Assert.Single(report.Products);
        Assert.Equal(StatusLevel.Error, product.Level);
        Assert.Contains("passt nicht zum Release", product.Status, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Funktion:userapp")]
    public void FreigabeMitFremdemFeldWirdAbgelehnt()
    {
        var text = Encoding.UTF8.GetString(FakeGitHub.ManifestBytes("Quiz", "1.2", 7, Files)).Replace("\"schemaVersion\": 1", "\"schemaVersion\": 1, \"extra\": true");
        Assert.Throws<UserAppPackageException>(() => UserAppPackage.ParseManifest(Encoding.UTF8.GetBytes(text)));
    }

    [Fact]
    [Trait("Category", "Funktion:userapp")]
    public async Task NeuererFreigegebenerStandBleibtUnberuehrt()
    {
        using var harness = WithUserApp();
        var root = harness.InRoot(DeliveryKinds.KnuddelsUserApps);
        Directory.CreateDirectory(Path.Combine(root, "Quiz"));
        File.WriteAllText(Path.Combine(root, "Quiz", "main.js"), "neuer");
        Directory.CreateDirectory(Path.Combine(root, UserAppPublisher.ApprovalsFolder));
        var newer = FakeGitHub.ManifestBytes("Quiz", "1.5", 9, ("main.js", "neuer"));
        File.WriteAllBytes(ApprovalPath(harness), newer);

        var report = await harness.RunAsync();

        var product = Assert.Single(report.Products);
        Assert.Equal(StatusLevel.Attention, product.Level);
        Assert.Equal("1.5", product.StoredVersion);
        Assert.Equal(newer, File.ReadAllBytes(ApprovalPath(harness)));
        Assert.Equal("neuer", File.ReadAllText(Path.Combine(root, "Quiz", "main.js")));
    }

    [Fact]
    [Trait("Category", "Funktion:userapp")]
    public async Task FreigabeErsetztAeltereVersionKonsistent()
    {
        using var harness = WithUserApp();
        var root = harness.InRoot(DeliveryKinds.KnuddelsUserApps);
        Directory.CreateDirectory(Path.Combine(root, "Quiz"));
        File.WriteAllText(Path.Combine(root, "Quiz", "alt.js"), "alt");
        Directory.CreateDirectory(Path.Combine(root, UserAppPublisher.ApprovalsFolder));
        File.WriteAllBytes(ApprovalPath(harness), FakeGitHub.ManifestBytes("Quiz", "1.1", 6, ("alt.js", "alt")));

        var first = await harness.RunAsync();
        Assert.True(Assert.Single(first.Products).CanApprove);
        Assert.Equal("1.1", first.Products[0].StoredVersion);

        await harness.Engine.ApproveAsync(harness.Settings, first.Products[0].Key, CancellationToken.None);

        Assert.False(File.Exists(Path.Combine(root, "Quiz", "alt.js")));
        Assert.Equal("app", File.ReadAllText(Path.Combine(root, "Quiz", "main.js")));
        Assert.Contains("\"appVersion\": \"1.2\"", File.ReadAllText(ApprovalPath(harness)), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Funktion:userapp")]
    public async Task VeraenderterBestandWirdNichtErsetzt()
    {
        using var harness = WithUserApp();
        harness.Settings.AutoApproveProducts.Add("testkonto/Knuddels#quiz");
        var root = harness.InRoot(DeliveryKinds.KnuddelsUserApps);
        Directory.CreateDirectory(Path.Combine(root, "Quiz"));
        File.WriteAllText(Path.Combine(root, "Quiz", "alt.js"), "von Hand geändert");
        Directory.CreateDirectory(Path.Combine(root, UserAppPublisher.ApprovalsFolder));
        File.WriteAllBytes(ApprovalPath(harness), FakeGitHub.ManifestBytes("Quiz", "1.1", 6, ("alt.js", "alt")));

        var report = await harness.RunAsync();

        Assert.Equal(StatusLevel.Error, Assert.Single(report.Products).Level);
        Assert.Equal("von Hand geändert", File.ReadAllText(Path.Combine(root, "Quiz", "alt.js")));
        Assert.Contains("\"appVersion\": \"1.1\"", File.ReadAllText(ApprovalPath(harness)), StringComparison.Ordinal);
    }

    private static byte[] Zip(params (string Path, string Content)[] files)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in files)
            {
                using var stream = archive.CreateEntry(path).Open();
                stream.Write(Encoding.UTF8.GetBytes(content));
            }
        }
        return buffer.ToArray();
    }
}
