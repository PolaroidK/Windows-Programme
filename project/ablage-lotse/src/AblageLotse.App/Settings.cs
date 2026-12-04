using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AblageLotse.Core;

namespace AblageLotse.App;

public sealed record AppSettings(string Repository = "", string Theme = "System", double? Left = null, double? Top = null,
    double? Width = null, double? Height = null, bool Maximized = false, string? LastFolder = null, bool NameHintDismissed = false);
public sealed class SettingsStore(string directory)
{
    public string DirectoryPath => directory;
    public AppSettings Load() => File.Exists(Path.Combine(directory, "settings.json"))
        ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path.Combine(directory, "settings.json"))) ?? new() : new();
    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(directory);
        AtomicFiles.WriteText(Path.Combine(directory, "settings.json"), JsonSerializer.Serialize(settings));
    }
    public string WatchedPath(string root) => Path.Combine(Path.GetDirectoryName(RulesPath(root))!, "watched.json");
    /// <summary>Zuletzt abgeglichener Archivstand der Zugänge (Git-Blob, kein Geheimnis).</summary>
    public string CredentialStatePath(string root) => Path.Combine(Path.GetDirectoryName(RulesPath(root))!, "credentials.json");
    public string FavoritesPath(string root) => Path.Combine(Path.GetDirectoryName(RulesPath(root))!, "favorites.json");
    public string RulesPath(string root) => Path.Combine(directory, "archives", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root.ToUpperInvariant())))[..20], "rules.json");
}
