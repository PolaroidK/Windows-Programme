using System.Text.Json.Serialization;

namespace Brieftaube.Core.GitHub;

public sealed record GitHubUser([property: JsonPropertyName("login")] string Login);

public sealed record GitHubOwner([property: JsonPropertyName("login")] string Login);

public sealed record GitHubRepository(
    [property: JsonPropertyName("full_name")] string FullName,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("owner")] GitHubOwner Owner,
    [property: JsonPropertyName("private")] bool IsPrivate,
    [property: JsonPropertyName("archived")] bool Archived);

public sealed record GitHubAsset(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("digest")] string? Digest,
    [property: JsonPropertyName("url")] string ApiUrl,
    [property: JsonPropertyName("state")] string? State)
{
    /// <summary>SHA-256 aus dem GitHub-Feld digest („sha256:&lt;hex&gt;“) in Kleinbuchstaben oder null.</summary>
    public string? Sha256 =>
        Digest is { Length: 71 } value && value.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
        && value.AsSpan(7).ContainsOnlyHex() ? value[7..].ToLowerInvariant() : null;
}

internal static class HexExtensions
{
    public static bool ContainsOnlyHex(this ReadOnlySpan<char> text)
    {
        foreach (var character in text) if (!char.IsAsciiHexDigit(character)) return false;
        return true;
    }
}

public sealed record GitHubRelease(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("tag_name")] string TagName,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("draft")] bool Draft,
    [property: JsonPropertyName("prerelease")] bool Prerelease,
    [property: JsonPropertyName("published_at")] DateTimeOffset? PublishedAt,
    [property: JsonPropertyName("assets")] IReadOnlyList<GitHubAsset> Assets);
