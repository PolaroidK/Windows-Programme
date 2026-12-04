using System.Net;
using System.Text;
using System.Text.Json;
using SprecherAI.Application;
using SprecherAI.Engine.ElevenLabs;

namespace SprecherAI.Tests;

public sealed class ElevenLabsApiTests
{
    [Fact(DisplayName = "Die Stimmensuche filtert serverseitig auf Deutsch, übernimmt mehrsprachige Treffer und behält Stimmen ohne Hörprobe")]
    [Trait("Category", "Funktion:api")]
    public async Task SearchVoices_UsesGermanFilterAndKeepsVoicesWithoutPreviews()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent("""
                {"voices":[
                  {"voice_id":"de-1","name":"Muster","category":"professional","language":"de","accent":"Standard","preview_url":"https://example.invalid/sample.mp3","description":"Warm","use_case":"narrative_story"},
                  {"voice_id":"en-1","name":"Mehrsprachig","language":"en","preview_url":"https://example.invalid/en.mp3","verified_languages":[{"language":"de","accent":"Standarddeutsch","preview_url":"https://example.invalid/de.mp3"}]},
                  {"voice_id":"de-2","name":"Ohne Probe","language":"de"}],
                  "has_more":true,"total_count":120}
                """)
        });
        using var client = CreateClient(handler);
        var api = new ElevenLabsApi(client);

        var page = await api.SearchVoicesAsync("synthetic-key", " Hörbuch & Podcast ", null, CancellationToken.None);

        Assert.Equal(3, page.Voices.Count);
        Assert.Equal("de-1", page.Voices[0].VoiceId);
        Assert.Equal("narrative_story", page.Voices[0].UseCase);
        Assert.Equal("de", page.Voices[1].Language);
        Assert.Equal("Standarddeutsch", page.Voices[1].Accent);
        Assert.Equal("https://example.invalid/de.mp3", page.Voices[1].PreviewUrl);
        Assert.Null(page.Voices[2].PreviewUrl);
        Assert.Equal("1", page.NextPageToken);
        Assert.Equal(120, page.TotalCount);
        Assert.Contains("language=de", handler.LastRequest!.RequestUri!.Query, StringComparison.Ordinal);
        Assert.Contains("search=H%C3%B6rbuch%20%26%20Podcast", handler.LastRequest.RequestUri.Query, StringComparison.Ordinal);
        Assert.Equal("synthetic-key", handler.LastRequest.Headers.GetValues("xi-api-key").Single());
    }

    [Theory(DisplayName = "Die Stimmensuche blättert mit Schlüssel seitenweise und begrenzt die anonyme Vorschau")]
    [Trait("Category", "Funktion:api")]
    [InlineData("synthetic-key", "2", 100, "3", 120)]
    [InlineData("", null, 3, null, null)]
    public async Task SearchVoices_PaginatesWithKeyAndLimitsAnonymousPreview(string key, string? token, int size, string? next, int? total)
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        { Content = JsonContent("""{"voices":[],"has_more":true,"total_count":120}""") });
        using var client = CreateClient(handler);
        var page = await new ElevenLabsApi(client).SearchVoicesAsync(key, "", token, CancellationToken.None);
        Assert.Equal(next, page.NextPageToken);
        Assert.Equal(total, page.TotalCount);
        Assert.Contains($"page_size={size}", handler.LastRequest!.RequestUri!.Query);
        Assert.Contains($"page={token ?? "0"}", handler.LastRequest.RequestUri.Query);
        Assert.Equal(!string.IsNullOrEmpty(key), handler.LastRequest.Headers.Contains("xi-api-key"));
    }

    [Fact(DisplayName = "Die Erzeugung schreibt die gelieferte Aufnahme und meldet den Abschluss")]
    [Trait("Category", "Funktion:api")]
    public async Task Generate_WritesSyntheticAudioAndReportsCompletion()
    {
        var audioBytes = Enumerable.Range(0, 256).Select(index => (byte)index).ToArray();
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(audioBytes)
        });
        using var client = CreateClient(handler);
        var api = new ElevenLabsApi(client);
        var folder = TestOrdner.Neu("API");
        var outputPath = Path.Combine(folder, "synthetic.mp3");
        var progress = new InlineProgress<double>();

        try
        {
            var output = await api.GenerateAsync("synthetic-key", "voice/id", "eleven_v4", "Testtext", new SpeechVoiceSettings(0.3, 0.8), outputPath, progress, CancellationToken.None);

            Assert.Equal(outputPath, output.FilePath);
            Assert.Equal(audioBytes, await File.ReadAllBytesAsync(outputPath));
            Assert.Contains("v1/text-to-speech/voice%2Fid?output_format=mp3_44100_128", handler.LastRequest!.RequestUri!.PathAndQuery, StringComparison.Ordinal);
            Assert.Equal("de", JsonDocument.Parse(handler.LastRequestBody!).RootElement.GetProperty("language_code").GetString());
            Assert.Equal(1, progress.Values[^1]);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact(DisplayName = "Anmeldefehler werden verständlich gemeldet, ohne den Schlüssel preiszugeben oder eine Datei anzulegen")]
    [Trait("Category", "Funktion:api")]
    public async Task Generate_MapsAuthenticationErrorsWithoutLeakingSecrets()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = JsonContent("""{"detail":{"message":"Invalid API key"}}""")
        });
        using var client = CreateClient(handler);
        var api = new ElevenLabsApi(client);
        var outputPath = Path.Combine(TestOrdner.Neu("API"), "error.mp3");

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => api.GenerateAsync(
            "synthetic-secret", "voice", "eleven_v4", "Text", new SpeechVoiceSettings(0.5, 0.5), outputPath, null, CancellationToken.None));

        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        Assert.Contains("API-Schlüssel", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("synthetic-secret", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(outputPath));
    }

    private static HttpClient CreateClient(StubHttpMessageHandler handler) => new(handler)
    {
        BaseAddress = new Uri("https://api.elevenlabs.io/")
    };

    private static StringContent JsonContent(string json) => new(json, Encoding.UTF8, "application/json");

    private sealed class InlineProgress<T> : IProgress<T>
    {
        public List<T> Values { get; } = [];

        public void Report(T value) => Values.Add(value);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastRequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LastRequest = request;
            if (request.Content is not null)
                LastRequestBody = await request.Content.ReadAsStringAsync(cancellationToken);
            return responseFactory(request);
        }
    }
}
