using System.IO;
using System.Text.Json;
using UpdateChecker.Models;

namespace UpdateChecker.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    /// <summary>Kennung von UpdateChecker; benennt den Datenordner unter %LOCALAPPDATA%.</summary>
    public const string Identity = "de.solvex.updatechecker";

    /// <summary>Bis Version 1.0 verwendeter Datenordner unter %LOCALAPPDATA%.</summary>
    public const string LegacyFolderName = "UpdateChecker";

    private readonly string _folder;
    public SettingsService(string? folder = null) => _folder = Path.GetFullPath(folder ?? Environment.GetEnvironmentVariable("UPDATECHECKER_DATA_ROOT") ?? DefaultFolder(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)));

    /// <summary>Datenordner der Kennung; übernimmt beim ersten Start Einstellungen und gespeicherte Anmeldung aus dem bisherigen Ordner.</summary>
    public static string DefaultFolder(string localApplicationData) =>
        LegacyDataMigration.Migrate(Path.Combine(localApplicationData, LegacyFolderName), Path.Combine(localApplicationData, Identity));
    private string SettingsPath => Path.Combine(_folder, "settings.json");
    private string TokenPath => Path.Combine(_folder, "solvex.token");

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath)) return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new();
        }
        catch { }
        return new();
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(_folder);
        var temp = SettingsPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(temp, SettingsPath, true);
    }

    public string? LoadRefreshToken()
    {
        try
        {
            if (!File.Exists(TokenPath)) return null;
            var encrypted = File.ReadAllBytes(TokenPath);
            return System.Text.Encoding.UTF8.GetString(System.Security.Cryptography.ProtectedData.Unprotect(encrypted, null, System.Security.Cryptography.DataProtectionScope.CurrentUser));
        }
        catch { return null; }
    }

    public void SaveRefreshToken(string token)
    {
        Directory.CreateDirectory(_folder);
        var bytes = System.Text.Encoding.UTF8.GetBytes(token);
        var encrypted = System.Security.Cryptography.ProtectedData.Protect(bytes, null, System.Security.Cryptography.DataProtectionScope.CurrentUser);
        var temporary = TokenPath + ".tmp";
        File.WriteAllBytes(temporary, encrypted);
        File.Move(temporary, TokenPath, true);
    }

    public void ClearRefreshToken()
    {
        if (File.Exists(TokenPath)) File.Delete(TokenPath);
    }
}
