using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Brieftaube.Tests;

/// <summary>
/// Simulierte GitHub-API ohne Netz und ohne echtes Token: Benutzer, Repositories mit Seiten, Releases mit ETag,
/// Contents-API und Asset-Downloads mit Weiterleitung auf einen fremden Download-Host.
/// </summary>
internal sealed class FakeGitHub : HttpMessageHandler
{
    public const string ApiHost = "api.github.test";
    public const string DownloadHost = "objects.github.test";
    public static readonly Uri ApiBase = new($"https://{ApiHost}/");

    private readonly Lock _gate = new();
    private long _nextId = 1000;

    public string Login { get; set; } = "testkonto";
    public string ValidToken { get; set; } = "testtoken-ohne-bedeutung-0001";
    public int RepositoryPageSize { get; set; } = 100;
    public List<FakeRepository> Repositories { get; } = [];
    public Dictionary<long, byte[]> Blobs { get; } = [];
    public List<Recorded> Requests { get; } = [];
    /// <summary>Optionaler Eingriff je Anfrage, etwa für Rate-Limit oder Ausfall.</summary>
    public Func<HttpRequestMessage, HttpResponseMessage?>? Intercept { get; set; }
    /// <summary>Download liefert andere Bytes als angekündigt (manipuliertes Asset).</summary>
    public HashSet<long> TamperedAssets { get; } = [];

    public sealed record Recorded(string Host, string PathAndQuery, bool HadAuthorization, string? IfNoneMatch, HttpStatusCode Status);

    public int Downloads => Requests.Count(request => request.Host == DownloadHost);
    public int Count(string pathPrefix) => Requests.Count(request => request.Host == ApiHost && request.PathAndQuery.StartsWith(pathPrefix, StringComparison.Ordinal));

    public FakeRepository AddRepository(string name, bool isPrivate = false)
    {
        var repository = new FakeRepository($"{Login}/{name}", name, isPrivate);
        Repositories.Add(repository);
        return repository;
    }

    public FakeRelease AddRelease(FakeRepository repository, string tag, string? title, params (string Name, byte[] Content)[] assets)
    {
        var release = new FakeRelease(NextId(), tag, title) { PublishedAt = DateTimeOffset.Parse("2026-11-01T10:00:00Z").AddMinutes(repository.Releases.Count) };
        foreach (var (name, content) in assets) release.Assets.Add(NewAsset(name, content));
        repository.Releases.Insert(0, release);
        return release;
    }

    public FakeAsset NewAsset(string name, byte[] content, bool withDigest = true)
    {
        var id = NextId();
        Blobs[id] = content;
        return new FakeAsset(id, name, content.Length, withDigest ? "sha256:" + Sha256(content) : null);
    }

    public static string Sha256(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    private long NextId() => Interlocked.Increment(ref _nextId);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = Intercept?.Invoke(request) ?? Route(request);
        response.RequestMessage = request;
        lock (_gate)
        {
            Requests.Add(new Recorded(request.RequestUri!.Host, request.RequestUri.PathAndQuery, request.Headers.Authorization is not null,
                request.Headers.TryGetValues("If-None-Match", out var values) ? values.First() : null, response.StatusCode));
        }
        return Task.FromResult(response);
    }

    private HttpResponseMessage Route(HttpRequestMessage request)
    {
        var uri = request.RequestUri!;
        if (uri.Host == DownloadHost)
        {
            // Der Download-Host darf die Anmeldung nie sehen.
            if (request.Headers.Authorization is not null) return new HttpResponseMessage(HttpStatusCode.BadRequest);
            var id = long.Parse(uri.AbsolutePath.Split('/')[^1]);
            var bytes = Blobs[id];
            if (TamperedAssets.Contains(id)) bytes = [.. bytes.Reverse()];
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        }
        if (uri.Host != ApiHost) return new HttpResponseMessage(HttpStatusCode.NotFound);
        if (request.Headers.Authorization?.Parameter != ValidToken) return Json(HttpStatusCode.Unauthorized, new { message = "Bad credentials" });

        var path = uri.AbsolutePath.TrimStart('/');
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        if (path == "user") return Json(HttpStatusCode.OK, new { login = Login });
        if (path == "user/repos")
        {
            var page = int.Parse(query["page"] ?? "1");
            var items = Repositories.Skip((page - 1) * RepositoryPageSize).Take(RepositoryPageSize)
                .Select(repository => new Dictionary<string, object>
                {
                    ["full_name"] = repository.FullName, ["name"] = repository.Name, ["owner"] = new { login = Login },
                    ["private"] = repository.IsPrivate, ["archived"] = false,
                }).ToList();
            var response = Json(HttpStatusCode.OK, items);
            if (page * RepositoryPageSize < Repositories.Count)
            {
                response.Headers.Add("Link", $"<https://{ApiHost}/user/repos?affiliation=owner&per_page=100&sort=full_name&page={page + 1}>; rel=\"next\"");
            }
            return response;
        }
        var parts = path.Split('/');
        if (parts.Length >= 4 && parts[0] == "repos")
        {
            var repository = Repositories.FirstOrDefault(item => item.FullName == $"{parts[1]}/{parts[2]}");
            if (repository is null) return Json(HttpStatusCode.NotFound, new { message = "Not Found" });
            if (parts.Length == 4 && parts[3] == "releases") return WithETag(request, Serialize(repository.Releases.Select(release => ToJson(repository, release)).ToList()));
            if (parts.Length == 6 && parts[3] == "releases" && parts[4] == "assets")
            {
                if (request.Headers.Accept.All(accept => accept.MediaType != "application/octet-stream")) return new HttpResponseMessage(HttpStatusCode.NotAcceptable);
                var redirect = new HttpResponseMessage(HttpStatusCode.Found);
                redirect.Headers.Location = new Uri($"https://{DownloadHost}/blob/{parts[5]}");
                return redirect;
            }
            if (parts[3] == "contents")
            {
                var file = string.Join('/', parts.Skip(4).Select(Uri.UnescapeDataString));
                return repository.Files.TryGetValue((query["ref"] ?? string.Empty, file), out var content)
                    ? WithETag(request, content)
                    : Json(HttpStatusCode.NotFound, new { message = "Not Found" });
            }
        }
        return Json(HttpStatusCode.NotFound, new { message = "Not Found" });
    }

    private static Dictionary<string, object?> ToJson(FakeRepository repository, FakeRelease release) => new()
    {
        ["id"] = release.Id, ["tag_name"] = release.Tag, ["name"] = release.Title, ["draft"] = release.Draft, ["prerelease"] = release.Prerelease,
        ["published_at"] = release.Draft ? null : release.PublishedAt,
        ["assets"] = release.Assets.Select(asset => new Dictionary<string, object?>
        {
            ["id"] = asset.Id, ["name"] = asset.Name, ["size"] = asset.Size, ["digest"] = asset.Digest, ["state"] = "uploaded",
            ["url"] = $"https://{ApiHost}/repos/{repository.FullName}/releases/assets/{asset.Id}",
        }).ToList(),
    };

    private static string Serialize(object value) => JsonSerializer.Serialize(value);

    private static HttpResponseMessage WithETag(HttpRequestMessage request, string body)
    {
        var etag = "\"" + Sha256(Encoding.UTF8.GetBytes(body))[..16] + "\"";
        if (request.Headers.TryGetValues("If-None-Match", out var values) && values.Contains(etag))
        {
            var notModified = new HttpResponseMessage(HttpStatusCode.NotModified);
            notModified.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue(etag);
            return notModified;
        }
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue(etag);
        return response;
    }

    public static HttpResponseMessage Json(HttpStatusCode status, object body) =>
        new(status) { Content = new StringContent(Serialize(body), Encoding.UTF8, "application/json") };

    /// <summary>UserApp-Release nach Vertrag: &lt;bereich&gt;-userapp.zip und &lt;bereich&gt;-freigabe.json.</summary>
    public static (byte[] Zip, byte[] Manifest) UserApp(string appName, string version, long build, params (string Path, string Content)[] files)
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
        return (buffer.ToArray(), ManifestBytes(appName, version, build, files));
    }

    public static byte[] ManifestBytes(string appName, string version, long build, params (string Path, string Content)[] files) =>
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["schemaVersion"] = 1, ["appName"] = appName, ["appVersion"] = version, ["buildNumber"] = build, ["releaseId"] = $"{appName}-{version}-{build}",
            ["files"] = files.OrderBy(file => file.Path, StringComparer.Ordinal).Select(file => new Dictionary<string, object>
            {
                ["path"] = file.Path, ["size"] = Encoding.UTF8.GetByteCount(file.Content), ["sha256"] = Sha256(Encoding.UTF8.GetBytes(file.Content)),
            }).ToList(),
        }, new JsonSerializerOptions { WriteIndented = true }) + "\n");
}

internal sealed class FakeRepository(string fullName, string name, bool isPrivate)
{
    public string FullName { get; } = fullName;
    public string Name { get; } = name;
    public bool IsPrivate { get; } = isPrivate;
    public List<FakeRelease> Releases { get; } = [];
    /// <summary>Dateien je (Tag, Pfad) für die Contents-API.</summary>
    public Dictionary<(string Ref, string Path), string> Files { get; } = [];
}

internal sealed class FakeRelease(long id, string tag, string? title)
{
    public long Id { get; } = id;
    public string Tag { get; } = tag;
    public string? Title { get; } = title;
    public bool Draft { get; set; }
    public bool Prerelease { get; set; }
    public DateTimeOffset PublishedAt { get; set; }
    public List<FakeAsset> Assets { get; } = [];
}

internal sealed record FakeAsset(long Id, string Name, long Size, string? Digest);
