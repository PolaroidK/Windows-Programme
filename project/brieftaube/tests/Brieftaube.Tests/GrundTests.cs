using Brieftaube.Core.Delivery;
using Brieftaube.Core.Sync;
using Xunit;

namespace Brieftaube.Tests;

/// <summary>Durchgehender Abgleich über alle Auslieferungsarten mit simulierter API.</summary>
public sealed class GrundTests
{
    internal static void Seed(FakeGitHub server)
    {
        var windows = server.AddRepository("Windows-Programme");
        windows.Files[("md-readedit/v1.2", "project/md-readedit/Directory.Build.props")] = "<Project><PropertyGroup><Product>MD ReadEdit</Product></PropertyGroup></Project>";
        server.AddRelease(windows, "md-readedit/v1.1", "MD ReadEdit 1.1", ("MDReadEdit-1.1-Setup.exe", Harness.Bytes("alt")));
        server.AddRelease(windows, "md-readedit/v1.2", "MD ReadEdit 1.2", ("MDReadEdit-1.2-Setup.exe", Harness.Bytes("setup 1.2")), ("SHA256SUMS-1.2.txt", Harness.Bytes("summen")));

        var android = server.AddRepository("Apps-Normal", isPrivate: true);
        android.Files[("bella-cucina/v2.0", "project/bella-cucina/signing/release.json")] =
            """{"produkt":"Bella Cucina","apks":[{"art":"App","modul":"app","datei":"Bella Cucina_{version}_APP.apk"},{"art":"Watch","modul":"wear","datei":"Bella Cucina_{version}_WATCH.apk"}]}""";
        server.AddRelease(android, "bella-cucina/v2.0", "Bella Cucina 2.0",
            ("Bella.Cucina_2.0_APP.apk", Harness.Bytes("apk app")), ("Bella.Cucina_2.0_WATCH.apk", Harness.Bytes("apk watch")));
        var draft = server.AddRelease(android, "bella-cucina/v2.1", "Bella Cucina 2.1", ("Bella.Cucina_2.1_APP.apk", Harness.Bytes("entwurf")));
        draft.Draft = true;

        var knuddels = server.AddRepository("Knuddels");
        var (zip, manifest) = FakeGitHub.UserApp("MischWerk", "0.1.473", 473, ("main.js", "app"), ("assets/bild.txt", "bild"));
        server.AddRelease(knuddels, "mischwerk/v0.1.473", "MischWerk 0.1.473", ("mischwerk-userapp.zip", zip), ("mischwerk-freigabe.json", manifest));
        server.AddRelease(knuddels, "quiz/v1.0", "Quiz 1.0");
        server.AddRelease(knuddels, "browser-scripts/v1.4", "Browser Scripts 1.4", ("helfer.user.js", Harness.Bytes("// skript")));

        server.AddRepository("Ohne-Releases");
    }

    [Fact]
    [Trait("Category", "Grundtest")]
    public async Task VollerAbgleichLegtAlleArtenAbUndBleibtBeimZweitenLaufOhneDownloads()
    {
        using var harness = new Harness();
        Seed(harness.Server);

        var report = await harness.RunAsync();

        Assert.True(report.Completed, report.Message);
        Assert.Equal("setup 1.2", File.ReadAllText(harness.InRoot("Windows", "MD ReadEdit", "MDReadEdit-1.2-Setup.exe")));
        Assert.False(File.Exists(harness.InRoot("Windows", "MD ReadEdit", "MDReadEdit-1.1-Setup.exe")));
        Assert.False(File.Exists(harness.InRoot("Windows", "MD ReadEdit", "SHA256SUMS-1.2.txt")));
        Assert.Equal("apk app", File.ReadAllText(harness.InRoot("Android", "Bella Cucina", "App", "Bella.Cucina_2.0_APP.apk")));
        Assert.Equal("apk watch", File.ReadAllText(harness.InRoot("Android", "Bella Cucina", "Watch", "Bella.Cucina_2.0_WATCH.apk")));
        Assert.Equal("// skript", File.ReadAllText(harness.InRoot(DeliveryKinds.Browser, "Browser Scripts", "helfer.user.js")));

        var bella = report.Products.Single(product => product.Key == "testkonto/Apps-Normal#bella-cucina");
        Assert.Equal("2.0", bella.LatestVersion);
        Assert.Equal(StatusLevel.New, bella.Level);
        var scripts = report.Products.Single(product => product.Area == "browser-scripts");
        Assert.DoesNotContain(scripts.Hints, hint => hint.Contains(DeliveryKinds.Other, StringComparison.Ordinal));
        var quiz = report.Products.Single(product => product.Area == "quiz");
        Assert.Equal(StatusLevel.Info, quiz.Level);
        Assert.Equal("Release ohne Dateien – lokal bereitstellen", quiz.Status);

        // UserApp: geprüft vorbereitet, aber ohne Klick nicht freigegeben.
        var mischwerk = report.Products.Single(product => product.Area == "mischwerk");
        Assert.True(mischwerk.CanApprove);
        Assert.False(Directory.Exists(harness.InRoot(DeliveryKinds.KnuddelsUserApps, "MischWerk")));
        Assert.Contains(report.NeedsAttention, product => product.Key == mischwerk.Key);
        var downloads = harness.Server.Downloads;
        Assert.Equal(6, downloads);

        var second = await harness.RunAsync();
        Assert.True(second.Completed);
        Assert.Equal(downloads, harness.Server.Downloads);
        Assert.Empty(second.NewFiles);
        Assert.Equal(StatusLevel.Ok, second.Products.Single(product => product.Key == bella.Key).Level);
        Assert.True(second.Products.Single(product => product.Key == mischwerk.Key).CanApprove);
        Assert.Contains(harness.Server.Requests, request => request.Status == System.Net.HttpStatusCode.NotModified);
    }

    [Fact]
    [Trait("Category", "Grundtest")]
    public async Task FreigabeUndNeustartBehaltenDenStand()
    {
        using var harness = new Harness();
        Seed(harness.Server);
        var first = await harness.RunAsync();
        var key = first.Products.Single(product => product.CanApprove).Key;

        harness.Restart();
        var approved = await harness.Engine.ApproveAsync(harness.Settings, key, CancellationToken.None);

        Assert.Equal("0.1.473", approved.StoredVersion);
        Assert.Equal("app", File.ReadAllText(harness.InRoot(DeliveryKinds.KnuddelsUserApps, "MischWerk", "main.js")));
        var approval = harness.InRoot(DeliveryKinds.KnuddelsUserApps, UserAppPublisher.ApprovalsFolder, "MischWerk.json");
        Assert.Equal(harness.Server.Blobs[harness.Server.Repositories[2].Releases[^1].Assets[1].Id], File.ReadAllBytes(approval));

        harness.Restart();
        var downloads = harness.Server.Downloads;
        var after = await harness.RunAsync();
        var status = after.Products.Single(product => product.Key == key);
        Assert.Equal(StatusLevel.Ok, status.Level);
        Assert.False(status.CanApprove);
        Assert.Equal(downloads, harness.Server.Downloads);
    }
}
