using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using SprecherAI.Application;

namespace SprecherAI.Engine.ElevenLabs;

public sealed class ElevenLabsApi : IElevenLabsApi
{
    private static readonly Uri ApiRoot = new("https://api.elevenlabs.io/");

    /// <summary>Kennung de.solvex.sprecherai mit Produktversion, etwa <c>de.solvex.sprecherai/1.1</c>.</summary>
    public static readonly string UserAgent = "de.solvex.sprecherai/" +
        (typeof(ElevenLabsApi).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0");
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient httpClient;

    public ElevenLabsApi() : this(CreateHttpClient()) { }

    public ElevenLabsApi(HttpClient httpClient)
    {
        this.httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { BaseAddress = ApiRoot, Timeout = TimeSpan.FromMinutes(3) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        return client;
    }

    public async Task<VoicePage> SearchVoicesAsync(string apiKey, string query, string? pageToken, CancellationToken cancellationToken)
    {
        var hasApiKey = !string.IsNullOrWhiteSpace(apiKey);
        var page = int.TryParse(pageToken, out var parsedPage) ? Math.Max(0, parsedPage) : 0;
        var pageSize = hasApiKey ? 100 : 3;
        var parameters = new List<string>
        {
            "language=de",
            $"page_size={pageSize}",
            $"page={page}",
            "include_custom_rates=false"
        };
        if (!string.IsNullOrWhiteSpace(query)) parameters.Add("search=" + Uri.EscapeDataString(query.Trim()));
        using var request = CreateRequest(HttpMethod.Get, "v1/shared-voices?" + string.Join('&', parameters), apiKey);
        using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = document.RootElement;
        var voices = new List<VoiceOption>();
        if (root.TryGetProperty("voices", out var voiceArray) && voiceArray.ValueKind == JsonValueKind.Array)
        {
            foreach (var voice in voiceArray.EnumerateArray())
            {
                var voiceId = ReadString(voice, "voice_id");
                var name = ReadString(voice, "name");
                if (string.IsNullOrWhiteSpace(voiceId) || string.IsNullOrWhiteSpace(name)) continue;
                var language = ReadString(voice, "language");
                var previewUrl = ReadString(voice, "preview_url");
                var accent = ReadString(voice, "accent");
                // language=de wird serverseitig angewendet. Die Hauptsprache kann trotzdem abweichen.
                if (voice.TryGetProperty("verified_languages", out var verified) && verified.ValueKind == JsonValueKind.Array)
                {
                    foreach (var variant in verified.EnumerateArray())
                    {
                        if (!string.Equals(ReadString(variant, "language"), "de", StringComparison.OrdinalIgnoreCase)) continue;
                        language = "de";
                        var germanPreview = ReadString(variant, "preview_url");
                        if (!string.IsNullOrWhiteSpace(germanPreview)) previewUrl = germanPreview;
                        var germanAccent = ReadString(variant, "accent");
                        if (!string.IsNullOrWhiteSpace(germanAccent)) accent = germanAccent;
                        break;
                    }
                }
                voices.Add(new VoiceOption(
                    voiceId,
                    name,
                    ReadString(voice, "category"),
                    language,
                    accent,
                    string.IsNullOrWhiteSpace(previewUrl) ? null : previewUrl,
                    ReadString(voice, "description"),
                    ReadString(voice, "use_case")));
            }
        }

        var hasMore = root.TryGetProperty("has_more", out var hasMoreValue) && hasMoreValue.ValueKind == JsonValueKind.True;
        var next = hasApiKey && hasMore ? (page + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        int? totalCount = root.TryGetProperty("total_count", out var count) && count.TryGetInt32(out var parsedCount) ? parsedCount : null;
        return new VoicePage(voices, next, hasApiKey ? totalCount : null);
    }

    public async Task<SpeechOutput> GenerateAsync(
        string apiKey,
        string voiceId,
        string modelId,
        string text,
        SpeechVoiceSettings settings,
        string outputPath,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(voiceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(settings);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);

        var requestBody = new
        {
            text,
            model_id = modelId,
            language_code = "de",
            voice_settings = new
            {
                stability = Math.Clamp(settings.Stability, 0d, 1d),
                similarity_boost = Math.Clamp(settings.SimilarityBoost, 0d, 1d),
                use_speaker_boost = true
            }
        };
        using var request = CreateRequest(HttpMethod.Post,
            $"v1/text-to-speech/{Uri.EscapeDataString(voiceId)}?output_format=mp3_44100_128", apiKey);
        request.Content = new StringContent(JsonSerializer.Serialize(requestBody, JsonOptions), Encoding.UTF8, "application/json");
        progress?.Report(0.05);
        using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using (var output = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            var buffer = new byte[81920];
            long received = 0;
            var total = response.Content.Headers.ContentLength;
            int read;
            while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                received += read;
                if (total is > 0) progress?.Report(Math.Clamp(0.1 + received / (double)total.Value * 0.85, 0.1, 0.95));
            }
        }

        if (!File.Exists(outputPath) || new FileInfo(outputPath).Length < 100)
        {
            if (File.Exists(outputPath)) File.Delete(outputPath);
            throw new InvalidDataException("ElevenLabs hat keine vollständige MP3-Datei zurückgegeben.");
        }
        progress?.Report(1);
        return new SpeechOutput(outputPath);
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, string path, string apiKey)
    {
        var request = new HttpRequestMessage(method, path);
        if (!string.IsNullOrWhiteSpace(apiKey)) request.Headers.Add("xi-api-key", apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(method == HttpMethod.Get ? "application/json" : "audio/mpeg"));
        return request;
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode) return;
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var detail = TryReadApiError(body);
        var message = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Der API-Schlüssel wurde abgelehnt oder hat keine Berechtigung für diese Aktion.",
            (HttpStatusCode)429 => "Das Nutzungskontingent ist aufgebraucht oder ElevenLabs begrenzt gerade die Anfragen.",
            HttpStatusCode.PaymentRequired => "Das ElevenLabs-Konto benötigt ein verfügbares Guthaben oder einen passenden Tarif.",
            _ => $"ElevenLabs meldet HTTP {(int)response.StatusCode}."
        };
        if (!string.IsNullOrWhiteSpace(detail)) message += " " + detail;
        throw new HttpRequestException(message, null, response.StatusCode);
    }

    private static string TryReadApiError(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return string.Empty;
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("detail", out var detail))
            {
                if (detail.ValueKind == JsonValueKind.String) return detail.GetString() ?? string.Empty;
                if (detail.ValueKind == JsonValueKind.Object && detail.TryGetProperty("message", out var message)) return message.GetString() ?? string.Empty;
            }
        }
        catch (JsonException) { }
        return string.Empty;
    }

    private static string ReadString(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

}
