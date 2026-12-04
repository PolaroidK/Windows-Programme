using System.Net;
using Brieftaube.Core.Auth;
using Brieftaube.Core.GitHub;
using Brieftaube.Core.Sync;
using Xunit;

namespace Brieftaube.Tests;

/// <summary>GitHub-Zugriff: Seiten, ETag, Rate-Limit, Anmeldung, Weiterleitung und Gerätecode.</summary>
public sealed class GitHubTests
{
    [Fact]
    [Trait("Category", "Funktion:github")]
    public async Task RepositoriesUeberMehrereSeitenUndOwnerAusDerApi()
    {
        using var harness = new Harness();
        harness.Server.Login = "jemand";
        harness.Server.RepositoryPageSize = 2;
        foreach (var name in new[] { "a", "b", "c", "d", "e" }) harness.Server.AddRepository(name);

        var repositories = await harness.Api.ListOwnRepositoriesAsync(CancellationToken.None);

        Assert.Equal(["jemand/a", "jemand/b", "jemand/c", "jemand/d", "jemand/e"], repositories.Select(repository => repository.FullName));
        Assert.Equal("jemand", (await harness.Api.GetUserAsync(CancellationToken.None)).Login);
    }

    [Fact]
    [Trait("Category", "Funktion:github")]
    public async Task BedingteAbfrageNutztETagAuchNachNeustart()
    {
        using var harness = new Harness();
        var repository = harness.Server.AddRepository("r");
        harness.Server.AddRelease(repository, "v1.0", "R 1.0");
        await harness.RunAsync();

        harness.Restart();
        await harness.RunAsync();

        var releases = harness.Server.Requests.Where(request => request.PathAndQuery.StartsWith("/repos/testkonto/r/releases", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, releases.Count);
        Assert.Null(releases[0].IfNoneMatch);
        Assert.NotNull(releases[1].IfNoneMatch);
        Assert.Equal(HttpStatusCode.NotModified, releases[1].Status);
    }

    [Fact]
    [Trait("Category", "Funktion:github")]
    public async Task RateLimitBeendetDenLaufMitWartezeitAusDenKoepfen()
    {
        using var harness = new Harness();
        GrundTests.Seed(harness.Server);
        await harness.RunAsync();
        var reset = DateTimeOffset.UtcNow.AddMinutes(17);
        harness.Server.Intercept = request =>
        {
            if (!request.RequestUri!.AbsolutePath.Contains("/releases", StringComparison.Ordinal)) return null;
            var response = FakeGitHub.Json(HttpStatusCode.Forbidden, new { message = "API rate limit exceeded" });
            response.Headers.Add("x-ratelimit-remaining", "0");
            response.Headers.Add("x-ratelimit-reset", reset.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture));
            return response;
        };

        var report = await harness.RunAsync();

        Assert.Equal(SyncAbort.RateLimited, report.Abort);
        Assert.Equal(reset.ToUnixTimeSeconds(), report.RetryAt!.Value.ToUnixTimeSeconds());
        Assert.NotEmpty(report.Products);
    }

    [Fact]
    [Trait("Category", "Funktion:github")]
    public void RetryAfterHatVorrang()
    {
        using var response = new HttpResponseMessage((HttpStatusCode)429);
        response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(90));
        var now = DateTimeOffset.Parse("2026-12-01T12:00:00Z");
        Assert.Equal(now.AddSeconds(90), GitHubApi.RateLimitUntil(response, now));
    }

    [Fact]
    [Trait("Category", "Funktion:github")]
    public async Task AbgelaufeneAnmeldungFuehrtZurAnmeldeaufforderung()
    {
        using var harness = new Harness();
        harness.Server.AddRepository("r");
        harness.Server.ValidToken = "anderes-token-0002-ohne-bedeutung";

        var report = await harness.RunAsync();

        Assert.Equal(SyncAbort.SignInRequired, report.Abort);
    }

    [Fact]
    [Trait("Category", "Funktion:github")]
    public async Task NetzausfallBeendetDenLaufOhneStandVerlust()
    {
        using var harness = new Harness();
        GrundTests.Seed(harness.Server);
        var first = await harness.RunAsync();
        harness.Server.Intercept = _ => throw new HttpRequestException("kein Netz");

        var report = await harness.RunAsync();

        Assert.Equal(SyncAbort.Offline, report.Abort);
        Assert.Equal(first.Products.Select(product => product.Key), report.Products.Select(product => product.Key));
    }

    [Fact]
    [Trait("Category", "Funktion:github")]
    public async Task DownloadHostSiehtKeineAnmeldung()
    {
        using var harness = new Harness();
        var repository = harness.Server.AddRepository("r");
        harness.Server.AddRelease(repository, "v1.0", "R 1.0", ("R-1.0.msi", Harness.Bytes("msi")));

        await harness.RunAsync();

        var download = Assert.Single(harness.Server.Requests, request => request.Host == FakeGitHub.DownloadHost);
        Assert.False(download.HadAuthorization);
        Assert.Equal(HttpStatusCode.OK, download.Status);
    }

    [Fact]
    [Trait("Category", "Funktion:github")]
    public async Task GeraetecodeAnmeldungMitWartenUndErneuerung()
    {
        var now = DateTimeOffset.Parse("2026-12-01T12:00:00Z");
        var polls = 0;
        var handler = new Responder(request =>
        {
            var body = request.Content!.ReadAsStringAsync().Result;
            if (request.RequestUri!.AbsolutePath.EndsWith("/device/code", StringComparison.Ordinal))
            {
                return FakeGitHub.Json(HttpStatusCode.OK, new { device_code = "dc", user_code = "ABCD-1234", verification_uri = "https://github.test/login/device", interval = 5, expires_in = 900 });
            }
            if (body.Contains("grant_type=refresh_token", StringComparison.Ordinal))
            {
                return FakeGitHub.Json(HttpStatusCode.OK, new { access_token = "neu-0003", expires_in = 28800, refresh_token = "r2", refresh_token_expires_in = 15897600 });
            }
            return ++polls < 3
                ? FakeGitHub.Json(HttpStatusCode.OK, new { error = polls == 1 ? "authorization_pending" : "slow_down", interval = 10 })
                : FakeGitHub.Json(HttpStatusCode.OK, new { access_token = "alt-0002", expires_in = 60, refresh_token = "r1", refresh_token_expires_in = 15897600 });
        });
        var delays = new List<TimeSpan>();
        var client = new DeviceFlowClient(new HttpClient(handler), "Iv1.test", "Test/1.0", new Uri("https://github.test/"), (delay, _) => { delays.Add(delay); return Task.CompletedTask; }, () => now);

        var code = await client.StartAsync(CancellationToken.None);
        var credential = await client.WaitForTokenAsync(code, CancellationToken.None);

        Assert.Equal("ABCD-1234", code.UserCode);
        Assert.Equal([TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)], delays);
        Assert.Equal("alt-0002", credential.AccessToken);
        Assert.DoesNotContain("alt-0002", credential.ToString(), StringComparison.Ordinal);

        var store = new MemoryTokenStore(credential);
        var auth = new AuthService(store, Core.Storage.NullLog.Instance, client, () => now);
        Assert.Equal("neu-0003", await auth.GetAccessTokenAsync(CancellationToken.None));
        Assert.Equal("r2", store.Read()!.RefreshToken);
    }

    [Theory]
    [Trait("Category", "Funktion:github")]
    [InlineData("access_denied", "abgelehnt")]
    [InlineData("expired_token", "abgelaufen")]
    [InlineData("device_flow_disabled", "nicht aktiviert")]
    public async Task GeraetecodeFehlerWerdenVerstaendlichGemeldet(string error, string text)
    {
        var handler = new Responder(_ => FakeGitHub.Json(HttpStatusCode.OK, new { error }));
        var client = new DeviceFlowClient(new HttpClient(handler), "Iv1.test", "Test/1.0", new Uri("https://github.test/"), (_, _) => Task.CompletedTask, () => DateTimeOffset.UnixEpoch);
        var code = new DeviceCode("dc", "X", new Uri("https://github.test/"), TimeSpan.FromSeconds(5), DateTimeOffset.UnixEpoch.AddMinutes(15));

        var exception = await Assert.ThrowsAsync<DeviceFlowException>(() => client.WaitForTokenAsync(code, CancellationToken.None));

        Assert.Contains(text, exception.Message, StringComparison.Ordinal);
    }

    private sealed class Responder(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(respond(request));
    }
}
