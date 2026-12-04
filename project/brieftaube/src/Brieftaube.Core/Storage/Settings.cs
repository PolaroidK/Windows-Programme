using System.Text.Json;

namespace Brieftaube.Core.Storage;

/// <summary>Einstellungen je Windows-Benutzer. Neue Repositories sind automatisch enthalten; gespeichert wird nur die Abwahl.</summary>
public sealed class Settings
{
    public const int MinimumIntervalMinutes = 5;
    public const int MaximumIntervalMinutes = 24 * 60;

    public int SchemaVersion { get; set; } = 1;
    public bool SetupCompleted { get; set; }
    /// <summary>Abweichender Ablageort; leer bedeutet &lt;Dokumente&gt;\Releases.</summary>
    public string? ReleaseRoot { get; set; }
    public int IntervalMinutes { get; set; } = 30;
    public bool Autostart { get; set; } = true;
    /// <summary>Abgewählte Repositories (owner/name).</summary>
    public List<string> ExcludedRepositories { get; set; } = [];
    /// <summary>Produkte, deren UserApp-Freigabe ohne Klick geschrieben wird (Produktschlüssel).</summary>
    public List<string> AutoApproveProducts { get; set; } = [];

    public bool IsIncluded(string repositoryFullName) =>
        !ExcludedRepositories.Contains(repositoryFullName, StringComparer.OrdinalIgnoreCase);

    public bool IsAutoApprove(string productKey) => AutoApproveProducts.Contains(productKey, StringComparer.Ordinal);

    public TimeSpan Interval => TimeSpan.FromMinutes(Math.Clamp(IntervalMinutes, MinimumIntervalMinutes, MaximumIntervalMinutes));
}

public sealed class SettingsCorruptException(string message, Exception inner) : Exception(message, inner);

public sealed class SettingsStore(string path)
{
    /// <summary>Fehlende Einstellungen ergeben die Vorgaben; beschädigte werden nicht still überschrieben.</summary>
    public Settings Load()
    {
        if (!File.Exists(path)) return new Settings();
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllBytes(path)) ?? throw new JsonException("Leere Einstellungen.");
            if (settings.SchemaVersion != 1) throw new JsonException("Unbekannte Version der Einstellungen.");
            settings.ExcludedRepositories ??= [];
            settings.AutoApproveProducts ??= [];
            settings.IntervalMinutes = Math.Clamp(settings.IntervalMinutes, Settings.MinimumIntervalMinutes, Settings.MaximumIntervalMinutes);
            return settings;
        }
        catch (JsonException exception)
        {
            throw new SettingsCorruptException($"Die Einstellungen in {path} sind beschädigt und bleiben unverändert erhalten.", exception);
        }
    }

    public void Save(Settings settings) => AtomicFile.WriteJson(path, settings);
}
