using System.Text.Json;

namespace Brieftaube.Core.Auth;

public sealed record DeviceCode(string Code, string UserCode, Uri VerificationUri, TimeSpan Interval, DateTimeOffset ExpiresAt);

public sealed class DeviceFlowException(string message) : Exception(message);

/// <summary>
/// Anmeldung per Gerätecode (OAuth Device Flow) mit der öffentlichen Client-ID einer GitHub-App oder OAuth-App.
/// Es wird kein Client-Geheimnis benötigt oder gespeichert.
/// </summary>
public sealed class DeviceFlowClient(HttpClient http, string clientId, string userAgent, Uri? loginBase = null, Func<TimeSpan, CancellationToken, Task>? delay = null, Func<DateTimeOffset>? clock = null)
{
    /// <summary>Für OAuth-Apps nötig, um private Repositories lesen zu können; GitHub-Apps ignorieren den Umfang.</summary>
    public const string OAuthScope = "repo";
    private readonly Uri _base = loginBase ?? new Uri("https://github.com/");
    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;
    private readonly Func<DateTimeOffset> _clock = clock ?? (() => DateTimeOffset.UtcNow);

    public async Task<DeviceCode> StartAsync(CancellationToken cancellationToken)
    {
        using var document = await PostAsync("login/device/code", [new("client_id", clientId), new("scope", OAuthScope)], cancellationToken).ConfigureAwait(false);
        var root = document.RootElement;
        if (root.TryGetProperty("error", out var error)) throw new DeviceFlowException(Explain(error.GetString()));
        var uri = root.GetProperty("verification_uri").GetString();
        if (uri is null || !Uri.TryCreate(uri, UriKind.Absolute, out var verification) || verification.Scheme != Uri.UriSchemeHttps)
        {
            throw new DeviceFlowException("GitHub liefert keine gültige Anmeldeadresse.");
        }
        return new DeviceCode(
            root.GetProperty("device_code").GetString() ?? throw new DeviceFlowException("Gerätecode fehlt."),
            root.GetProperty("user_code").GetString() ?? throw new DeviceFlowException("Anmeldecode fehlt."),
            verification,
            TimeSpan.FromSeconds(Math.Max(5, root.TryGetProperty("interval", out var interval) ? interval.GetInt32() : 5)),
            _clock().AddSeconds(root.TryGetProperty("expires_in", out var expires) ? expires.GetInt32() : 900));
    }

    /// <summary>Wartet, bis der Nutzer den Code im Browser bestätigt hat.</summary>
    public async Task<StoredCredential> WaitForTokenAsync(DeviceCode code, CancellationToken cancellationToken)
    {
        var interval = code.Interval;
        while (_clock() < code.ExpiresAt)
        {
            await _delay(interval, cancellationToken).ConfigureAwait(false);
            using var document = await PostAsync("login/oauth/access_token",
                [new("client_id", clientId), new("device_code", code.Code), new("grant_type", "urn:ietf:params:oauth:grant-type:device_code")],
                cancellationToken).ConfigureAwait(false);
            var root = document.RootElement;
            if (root.TryGetProperty("access_token", out _)) return ToCredential(root);
            switch (root.TryGetProperty("error", out var error) ? error.GetString() : null)
            {
                case "authorization_pending":
                    continue;
                case "slow_down":
                    interval = root.TryGetProperty("interval", out var next) ? TimeSpan.FromSeconds(next.GetInt32()) : interval + TimeSpan.FromSeconds(5);
                    continue;
                case var other:
                    throw new DeviceFlowException(Explain(other));
            }
        }
        throw new DeviceFlowException("Der Anmeldecode ist abgelaufen. Bitte erneut anmelden.");
    }

    /// <summary>Erneuert ein ablaufendes Token einer GitHub-App; null, wenn das nicht möglich ist.</summary>
    public async Task<StoredCredential?> RefreshAsync(StoredCredential credential, CancellationToken cancellationToken)
    {
        if (credential.RefreshToken is null || credential.RefreshExpiresAt is { } until && until <= _clock()) return null;
        using var document = await PostAsync("login/oauth/access_token",
            [new("client_id", clientId), new("grant_type", "refresh_token"), new("refresh_token", credential.RefreshToken)],
            cancellationToken).ConfigureAwait(false);
        return document.RootElement.TryGetProperty("access_token", out _) ? ToCredential(document.RootElement) : null;
    }

    private StoredCredential ToCredential(JsonElement root)
    {
        DateTimeOffset? Seconds(string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? _clock().AddSeconds(value.GetInt64()) : null;
        return new StoredCredential(
            StoredCredential.DeviceFlow,
            root.GetProperty("access_token").GetString() ?? throw new DeviceFlowException("Zugriffstoken fehlt."),
            Seconds("expires_in"),
            root.TryGetProperty("refresh_token", out var refresh) ? refresh.GetString() : null,
            Seconds("refresh_token_expires_in"));
    }

    private async Task<JsonDocument> PostAsync(string path, KeyValuePair<string, string>[] form, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_base, path)) { Content = new FormUrlEncodedContent(form) };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.UserAgent.ParseAdd(userAgent);
        try
        {
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode && !body.TrimStart().StartsWith('{')) throw new DeviceFlowException($"GitHub lehnt die Anmeldung ab (HTTP {(int)response.StatusCode}).");
            return JsonDocument.Parse(body);
        }
        catch (HttpRequestException exception)
        {
            throw new DeviceFlowException($"Keine Verbindung zu GitHub ({exception.Message}).");
        }
        catch (JsonException)
        {
            throw new DeviceFlowException("GitHub liefert eine unerwartete Antwort.");
        }
    }

    private static string Explain(string? error) => error switch
    {
        "expired_token" => "Der Anmeldecode ist abgelaufen. Bitte erneut anmelden.",
        "access_denied" => "Die Anmeldung wurde im Browser abgelehnt.",
        "device_flow_disabled" => "Für diese App ist die Anmeldung per Gerätecode in GitHub nicht aktiviert.",
        "incorrect_client_credentials" => "Die eingestellte Client-ID ist GitHub nicht bekannt.",
        "unsupported_grant_type" or "incorrect_device_code" => "GitHub hat die Anmeldung nicht angenommen. Bitte erneut anmelden.",
        _ => "Die Anmeldung bei GitHub ist fehlgeschlagen.",
    };
}
