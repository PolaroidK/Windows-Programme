using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace UpdateChecker.Services;

public sealed class SolvexService
{
    private const string ApiKey = "AIzaSyAvwfdIhHermbjYtWMnMfdShww2m40P9sc";
    private const string ProjectId = "solvex-ba8d1";
    private const string Collection = "apps";
    private static readonly HttpClient SharedHttp = CreateSharedHttp();
    private readonly HttpClient _http;
    private readonly SettingsService _settings;
    private string? _idToken;
    private string? _refreshToken;
    private bool _persistLogin;
    private DateTimeOffset _expiresAt;

    public SolvexService(SettingsService settings, HttpClient? http = null)
    {
        _settings = settings;
        _http = http ?? SharedHttp;
    }

    /// <summary>Kennung de.solvex.updatechecker mit Produktversion, etwa <c>de.solvex.updatechecker/1.1</c>.</summary>
    public static string UserAgent => SettingsService.Identity + "/" +
        (typeof(SolvexService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0");

    private static HttpClient CreateSharedHttp()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        return client;
    }

    public async Task<bool> HasSavedLoginAsync()
    {
        var refresh = _settings.LoadRefreshToken();
        if (string.IsNullOrWhiteSpace(refresh)) return false;
        try { _persistLogin = true; await RefreshAsync(refresh, default); return true; }
        catch { return false; }
    }

    public async Task SignInAsync(string email, string password, bool remember = true)
    {
        var url = $"https://identitytoolkit.googleapis.com/v1/accounts:signInWithPassword?key={ApiKey}";
        using var response = await _http.PostAsJsonAsync(url, new { email, password, returnSecureToken = true });
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException(FriendlyAuthError(body));
        using var doc = JsonDocument.Parse(body);
        var id = RequiredToken(doc.RootElement, "idToken");
        var refresh = RequiredToken(doc.RootElement, "refreshToken");
        if (remember) _settings.SaveRefreshToken(refresh);
        else _settings.ClearRefreshToken();
        _idToken = id;
        _refreshToken = refresh;
        _persistLogin = remember;
        _expiresAt = Expiry(doc.RootElement, "expiresIn");
    }

    public void SignOut()
    {
        _settings.ClearRefreshToken();
        _idToken = null;
        _refreshToken = null;
        _expiresAt = default;
        _persistLogin = false;
    }

    public void SetRememberLogin(bool remember)
    {
        if (!remember) _settings.ClearRefreshToken();
        else if (!string.IsNullOrEmpty(_refreshToken)) _settings.SaveRefreshToken(_refreshToken);
        _persistLogin = remember;
    }

    public async Task<IReadOnlyList<SolvexApp>> GetAppsAsync(CancellationToken cancellationToken = default)
    {
        await EnsureTokenAsync(cancellationToken);
        var endpoint = $"https://firestore.googleapis.com/v1/projects/{ProjectId}/databases/(default)/documents/{Collection}?pageSize=300";
        var apps = new List<SolvexApp>();
        while (true)
        {
            using var response = await ReadPageAsync(endpoint, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"Solvex konnte nicht gelesen werden (HTTP {(int)response.StatusCode}). Bitte Anmeldung und Verbindung prüfen.");
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.TryGetProperty("documents", out var documents))
            {
                foreach (var document in documents.EnumerateArray())
                {
                    var fields = document.TryGetProperty("fields", out var fieldsElement) ? DecodeFields(fieldsElement) : new Dictionary<string, JsonNode?>();
                    var id = document.GetProperty("name").GetString()?.Split('/').Last() ?? "";
                    fields["__doc_id"] = JsonValue.Create(id);
                    var name = Pick(fields, "appName", "name", "title", "displayName") ?? Pick(fields, "packageName", "package", "appId", "id", "slug") ?? id;
                    var owner = Pick(fields, "ownerEmail", "publisherName", "developer", "author", "owner", "publisher") ?? "";
                    apps.Add(new SolvexApp
                    {
                        Id = Pick(fields, "packageName", "package", "appId", "id", "slug") ?? id,
                        WatchId = Pick(fields, "wearPackageName", "watchPackageName"),
                        PublisherId = Pick(fields, "publisherId", "publisher_id") ?? "",
                        Name = name,
                        Version = Pick(fields, "version", "versionName", "latestVersion"),
                        WatchVersion = Pick(fields, "wearVersion", "watchVersion", "versionWatch"),
                        Developer = owner,
                        Url = $"https://solvex-store.web.app/apps/{Uri.EscapeDataString(id)}",
                        RawFields = fields
                    });
                }
            }
            if (!json.RootElement.TryGetProperty("nextPageToken", out var next) || string.IsNullOrEmpty(next.GetString())) break;
            endpoint = $"https://firestore.googleapis.com/v1/projects/{ProjectId}/databases/(default)/documents/{Collection}?pageSize=300&pageToken={Uri.EscapeDataString(next.GetString()!)}";
        }
        return apps;
    }

    public async Task<IReadOnlyList<SolvexWindowsApp>> GetWindowsAppsAsync(CancellationToken cancellationToken = default)
    {
        await EnsureTokenAsync(cancellationToken);
        var endpoint = $"https://firestore.googleapis.com/v1/projects/{ProjectId}/databases/(default)/documents/windowsApps?pageSize=300";
        var apps = new List<SolvexWindowsApp>();
        while (true)
        {
            using var response = await ReadPageAsync(endpoint, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"Der Windows-Katalog von Solvex konnte nicht gelesen werden (HTTP {(int)response.StatusCode}). Bitte Anmeldung und Administratorzugriff prüfen.");
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (json.RootElement.TryGetProperty("documents", out var documents))
            {
                foreach (var document in documents.EnumerateArray())
                {
                    var fields = document.TryGetProperty("fields", out var fieldsElement) ? DecodeFields(fieldsElement) : new Dictionary<string, JsonNode?>();
                    var id = document.GetProperty("name").GetString()?.Split('/').Last() ?? "";
                    var name = Pick(fields, "name", "appName", "displayName") ?? id;
                    apps.Add(new SolvexWindowsApp
                    {
                        Id = id,
                        Name = name,
                        Version = Pick(fields, "version"),
                        Description = Pick(fields, "description") ?? "",
                        Developer = Pick(fields, "ownerEmail", "publisherName", "developer", "owner") ?? "",
                        PublisherId = Pick(fields, "publisherId", "publisher_id") ?? "",
                        ArchiveUrl = Pick(fields, "archiveUrl") ?? "",
                        FileName = Pick(fields, "fileName") ?? ""
                    });
                }
            }
            if (!json.RootElement.TryGetProperty("nextPageToken", out var next) || string.IsNullOrEmpty(next.GetString())) break;
            endpoint = $"https://firestore.googleapis.com/v1/projects/{ProjectId}/databases/(default)/documents/windowsApps?pageSize=300&pageToken={Uri.EscapeDataString(next.GetString()!)}";
        }
        return apps;
    }

    private async Task EnsureTokenAsync(CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(_idToken) && DateTimeOffset.UtcNow < _expiresAt) return;
        if (_refreshToken is null)
        {
            _refreshToken = _settings.LoadRefreshToken();
            _persistLogin = !string.IsNullOrEmpty(_refreshToken);
        }
        if (string.IsNullOrEmpty(_refreshToken)) throw new InvalidOperationException("Bitte melde dich bei Solvex an.");
        await RefreshAsync(_refreshToken, cancellationToken);
    }

    private async Task<HttpResponseMessage> ReadPageAsync(string endpoint, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _idToken);
            var response = await _http.SendAsync(request, cancellationToken);
            if (response.StatusCode != System.Net.HttpStatusCode.Unauthorized || attempt != 0 || _refreshToken is null) return response;
            response.Dispose();
            await RefreshAsync(_refreshToken, cancellationToken);
        }
    }

    private async Task RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var url = $"https://securetoken.googleapis.com/v1/token?key={ApiKey}";
        using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "refresh_token", ["refresh_token"] = refreshToken });
        using var response = await _http.PostAsync(url, content, cancellationToken);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("Die Solvex-Anmeldung ist abgelaufen. Bitte erneut anmelden.");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var id = RequiredToken(json.RootElement, "id_token");
        var next = json.RootElement.TryGetProperty("refresh_token", out var rotated) ? rotated.GetString() : refreshToken;
        if (string.IsNullOrWhiteSpace(next)) throw new InvalidOperationException("Die Solvex-Anmeldung ist unvollständig. Bitte erneut anmelden.");
        if (_persistLogin) _settings.SaveRefreshToken(next);
        _idToken = id;
        _refreshToken = next;
        _expiresAt = Expiry(json.RootElement, "expires_in");
    }

    private static string RequiredToken(JsonElement data, string field) =>
        data.TryGetProperty(field, out var value) && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()! : throw new InvalidOperationException("Solvex lieferte keine vollständige Anmeldung.");

    private static DateTimeOffset Expiry(JsonElement data, string field) => DateTimeOffset.UtcNow.AddSeconds(
        data.TryGetProperty(field, out var value) && int.TryParse(value.ToString(), out var seconds) ? Math.Max(0, seconds - 60) : 0);

    private static Dictionary<string, JsonNode?> DecodeFields(JsonElement fields)
    {
        var result = new Dictionary<string, JsonNode?>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields.EnumerateObject()) result[field.Name] = DecodeValue(field.Value);
        return result;
    }

    private static JsonNode? DecodeValue(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        foreach (var key in new[] { "stringValue", "timestampValue", "booleanValue", "doubleValue", "integerValue" })
            if (element.TryGetProperty(key, out var value)) return JsonValue.Create(value.ToString());
        if (element.TryGetProperty("arrayValue", out var array) && array.TryGetProperty("values", out var values))
        {
            var list = new JsonArray(); foreach (var child in values.EnumerateArray()) list.Add(DecodeValue(child)); return list;
        }
        if (element.TryGetProperty("mapValue", out var map) && map.TryGetProperty("fields", out var fields))
        {
            var obj = new JsonObject(); foreach (var field in fields.EnumerateObject()) obj[field.Name] = DecodeValue(field.Value); return obj;
        }
        return null;
    }

    private static string? Pick(Dictionary<string, JsonNode?> fields, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (!fields.TryGetValue(key, out var value) || value is null) continue;
            if (value is JsonArray array) return string.Join(", ", array.Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x)));
            return value.ToString();
        }
        return null;
    }

    private static string FriendlyAuthError(string body)
    {
        foreach (var (code, text) in new Dictionary<string, string> { ["INVALID_LOGIN_CREDENTIALS"] = "E-Mail oder Passwort stimmt nicht.", ["INVALID_PASSWORD"] = "Das Passwort stimmt nicht.", ["EMAIL_NOT_FOUND"] = "Diese E-Mail ist im Store nicht registriert.", ["USER_DISABLED"] = "Dieser Account ist deaktiviert.", ["TOO_MANY_ATTEMPTS_TRY_LATER"] = "Zu viele Anmeldeversuche. Bitte warte kurz." })
            if (body.Contains(code, StringComparison.OrdinalIgnoreCase)) return text;
        return "Die Anmeldung bei Solvex ist fehlgeschlagen. Bitte Zugangsdaten und Verbindung prüfen.";
    }
}

public sealed class SolvexApp
{
    public string Id { get; init; } = "";
    public string? WatchId { get; init; }
    public string PublisherId { get; init; } = "";
    public string Name { get; init; } = "";
    public string? Version { get; init; }
    public string? WatchVersion { get; init; }
    public string Developer { get; init; } = "";
    public string Url { get; init; } = "";
    public Dictionary<string, JsonNode?> RawFields { get; init; } = new();
}

public sealed class SolvexWindowsApp
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string? Version { get; init; }
    public string Description { get; init; } = "";
    public string Developer { get; init; } = "";
    public string PublisherId { get; init; } = "";
    public string ArchiveUrl { get; init; } = "";
    public string FileName { get; init; } = "";
}
