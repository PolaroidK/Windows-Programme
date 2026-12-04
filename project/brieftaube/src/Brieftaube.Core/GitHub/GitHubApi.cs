using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Brieftaube.Core.Auth;
using Brieftaube.Core.Storage;

namespace Brieftaube.Core.GitHub;

/// <summary>
/// Lesender Zugriff auf die GitHub-REST-API. Bedingte Abfragen über ETag, Rate-Limit mit Wartezeit aus den
/// Antwortköpfen, Weiterleitungen werden selbst verfolgt und verlieren beim Wechsel des Hosts die Anmeldung.
/// </summary>
public sealed partial class GitHubApi
{
    public const int MaxReleasePages = 10;
    private const int MaxRedirects = 5;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = false };
    private readonly HttpClient _http;
    private readonly ITokenSource _tokens;
    private readonly IResponseCache _cache;
    private readonly ILog _log;
    private readonly Uri _apiBase;
    private readonly string _userAgent;

    /// <param name="http">HttpClient ohne automatische Weiterleitung (siehe <see cref="CreateHandler"/>).</param>
    public GitHubApi(HttpClient http, ITokenSource tokens, IResponseCache cache, ILog log, string userAgent, Uri? apiBase = null)
    {
        _http = http;
        _tokens = tokens;
        _cache = cache;
        _log = log;
        _userAgent = userAgent;
        _apiBase = apiBase ?? new Uri("https://api.github.com/");
    }

    public static HttpMessageHandler CreateHandler() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10),
        ConnectTimeout = TimeSpan.FromSeconds(20),
    };

    public async Task<GitHubUser> GetUserAsync(CancellationToken cancellationToken) =>
        Deserialize<GitHubUser>(await ReadBodyAsync("user", cancellationToken).ConfigureAwait(false));

    /// <summary>Alle Repositories des angemeldeten Kontos (Besitzer), ohne feste Namen.</summary>
    public async Task<IReadOnlyList<GitHubRepository>> ListOwnRepositoriesAsync(CancellationToken cancellationToken)
    {
        var result = new List<GitHubRepository>();
        string? next = "user/repos?affiliation=owner&per_page=100&sort=full_name";
        for (var page = 0; next is not null && page < 50; page++)
        {
            var response = await SendCachedAsync(next, cancellationToken).ConfigureAwait(false);
            result.AddRange(Deserialize<List<GitHubRepository>>(response.Body));
            next = response.Next;
        }
        return result;
    }

    /// <summary>Releases eines Repositorys, neueste zuerst. NotModified: die erste Seite ist unverändert.</summary>
    public async Task<(IReadOnlyList<GitHubRelease> Releases, bool NotModified)> ListReleasesAsync(string repository, CancellationToken cancellationToken)
    {
        var result = new List<GitHubRelease>();
        var notModified = true;
        string? next = $"repos/{repository}/releases?per_page=100";
        for (var page = 0; next is not null && page < MaxReleasePages; page++)
        {
            var response = await SendCachedAsync(next, cancellationToken).ConfigureAwait(false);
            if (page == 0) notModified = response.NotModified;
            result.AddRange(Deserialize<List<GitHubRelease>>(response.Body));
            next = response.Next;
        }
        return (result, notModified);
    }

    /// <summary>Textdatei am Tag (Contents-API) oder null, wenn sie dort nicht existiert.</summary>
    public async Task<string?> GetFileAtRefAsync(string repository, string path, string reference, CancellationToken cancellationToken)
    {
        var url = $"repos/{repository}/contents/{string.Join('/', path.Split('/').Select(Uri.EscapeDataString))}?ref={Uri.EscapeDataString(reference)}";
        try
        {
            return (await SendCachedAsync(url, cancellationToken, "application/vnd.github.raw+json").ConfigureAwait(false)).Body;
        }
        catch (GitHubAccessException exception) when (exception.StatusCode == 404)
        {
            return null;
        }
    }

    /// <summary>Lädt eine Release-Datei in den Zielstrom; die Prüfung übernimmt der Aufrufer.</summary>
    public async Task DownloadAssetAsync(GitHubAsset asset, Stream destination, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(new Uri(asset.ApiUrl), "application/octet-stream", null, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        try
        {
            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await source.CopyToAsync(destination, 1 << 16, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException && !cancellationToken.IsCancellationRequested)
        {
            throw new GitHubUnavailableException("Der Download wurde unterbrochen.", exception);
        }
    }

    private async Task<string> ReadBodyAsync(string relative, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(new Uri(_apiBase, relative), "application/vnd.github+json", null, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed record Page(string Body, string? Next, bool NotModified);

    private async Task<Page> SendCachedAsync(string relative, CancellationToken cancellationToken, string accept = "application/vnd.github+json")
    {
        var uri = new Uri(_apiBase, relative);
        var key = accept + " " + uri.AbsoluteUri;
        var cached = _cache.TryGet(key, out var entry) ? entry : null;
        using var response = await SendAsync(uri, accept, cached?.ETag, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotModified && cached is not null)
        {
            return new Page(cached.Body, NextLink(response), true);
        }
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (response.Headers.ETag is { } etag) _cache.Set(key, new CachedResponse(etag.ToString(), body));
        return new Page(body, NextLink(response), false);
    }

    private async Task<HttpResponseMessage> SendAsync(Uri uri, string accept, string? etag, HttpCompletionOption completion, CancellationToken cancellationToken)
    {
        var renewed = false;
        while (true)
        {
            var token = await _tokens.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false)
                ?? throw new GitHubAuthException("Nicht bei GitHub angemeldet.");
            var response = await SendFollowingRedirectsAsync(uri, accept, etag, token, completion, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.Unauthorized) return response;
            response.Dispose();
            if (renewed || !await _tokens.RenewAfterRejectionAsync(cancellationToken).ConfigureAwait(false))
            {
                throw new GitHubAuthException("Die GitHub-Anmeldung ist abgelaufen oder wurde entzogen. Bitte erneut anmelden.");
            }
            renewed = true;
        }
    }

    private async Task<HttpResponseMessage> SendFollowingRedirectsAsync(Uri uri, string accept, string? etag, string token, HttpCompletionOption completion, CancellationToken cancellationToken)
    {
        var current = uri;
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.UserAgent.ParseAdd(_userAgent);
            request.Headers.Accept.ParseAdd(accept);
            // Anmeldung und API-Version nur an den API-Host, nie an Download-Server nach einer Weiterleitung.
            if (current.Host.Equals(_apiBase.Host, StringComparison.OrdinalIgnoreCase))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
                if (etag is not null) request.Headers.TryAddWithoutValidation("If-None-Match", etag);
            }
            HttpResponseMessage response;
            try
            {
                response = await _http.SendAsync(request, completion, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException exception)
            {
                throw new GitHubUnavailableException("Keine Verbindung zu GitHub.", exception);
            }
            catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                throw new GitHubUnavailableException("GitHub antwortet nicht rechtzeitig.", exception);
            }
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is { } location)
            {
                current = location.IsAbsoluteUri ? location : new Uri(current, location);
                response.Dispose();
                if (current.Scheme != Uri.UriSchemeHttps) throw new GitHubUnavailableException("GitHub leitet auf eine unsichere Adresse weiter.");
                continue;
            }
            return response;
        }
        throw new GitHubUnavailableException("Zu viele Weiterleitungen.");
    }

    private async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode) return;
        var status = (int)response.StatusCode;
        if (status is 403 or 429 && RateLimitUntil(response) is { } until)
        {
            _log.Warn($"Rate-Limit erreicht bis {until:O}.");
            throw new GitHubRateLimitException(until);
        }
        if (status >= 500) throw new GitHubUnavailableException($"GitHub ist gestört (HTTP {status}).");
        var detail = await SafeMessageAsync(response, cancellationToken).ConfigureAwait(false);
        throw new GitHubAccessException(status switch
        {
            403 => $"Zugriff verweigert{detail}. Die Anmeldung braucht Lesezugriff auf Inhalte und Metadaten.",
            404 => $"Nicht gefunden oder kein Zugriff{detail}.",
            _ => $"GitHub lehnt die Abfrage ab (HTTP {status}){detail}.",
        }, status);
    }

    internal static DateTimeOffset? RateLimitUntil(HttpResponseMessage response, DateTimeOffset? now = null)
    {
        var at = now ?? DateTimeOffset.UtcNow;
        if (response.Headers.RetryAfter is { } retry)
        {
            if (retry.Delta is { } delta) return at + delta;
            if (retry.Date is { } date) return date;
        }
        if (Header(response, "x-ratelimit-remaining") == "0"
            && long.TryParse(Header(response, "x-ratelimit-reset"), NumberStyles.None, CultureInfo.InvariantCulture, out var reset))
        {
            return DateTimeOffset.FromUnixTimeSeconds(reset);
        }
        // Sekundäres Limit ohne Angaben: GitHub empfiehlt mindestens eine Minute Pause.
        return Header(response, "x-ratelimit-remaining") is null && (int)response.StatusCode == 429 ? at.AddMinutes(1) : null;
    }

    private static string? Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;

    private static async Task<string> SafeMessageAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            return document.RootElement.TryGetProperty("message", out var message) && message.GetString() is { Length: > 0 and < 200 } text
                ? $" ({FileLog.Redact(text)})" : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    private string? NextLink(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Link", out var values)) return null;
        var match = NextPattern().Match(string.Join(',', values));
        if (!match.Success || !Uri.TryCreate(match.Groups[1].Value, UriKind.Absolute, out var next)) return null;
        return next.Host.Equals(_apiBase.Host, StringComparison.OrdinalIgnoreCase) ? _apiBase.MakeRelativeUri(next).OriginalString : null;
    }

    private static T Deserialize<T>(string body)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(body, JsonOptions) ?? throw new JsonException("Leere Antwort.");
        }
        catch (JsonException exception)
        {
            throw new GitHubUnavailableException("GitHub liefert eine unerwartete Antwort.", exception);
        }
    }

    [GeneratedRegex("<([^>]+)>;\\s*rel=\"next\"")]
    private static partial Regex NextPattern();

}
