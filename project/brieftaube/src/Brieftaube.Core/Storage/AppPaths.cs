namespace Brieftaube.Core.Storage;

/// <summary>
/// Orte je Windows-Benutzer: Programmdaten unter %LOCALAPPDATA%\de.solvex.brieftaube, Ablage-Vorgabe
/// &lt;Dokumente&gt;\Releases über die Known-Folder-Zuordnung (auch bei umgeleitetem oder OneDrive-Dokumente-Ordner).
/// </summary>
public sealed record AppPaths(string DataDirectory, string DefaultReleaseRoot)
{
    public string SettingsFile => Path.Combine(DataDirectory, "einstellungen.json");
    public string StateFile => Path.Combine(DataDirectory, "zustand.json");
    public string CacheFile => Path.Combine(DataDirectory, "abfragen.json");
    public string LedgerFile => Path.Combine(DataDirectory, "abgelegt.json");
    public string LogFile => Path.Combine(DataDirectory, "protokoll.log");
    public string StagingDirectory => Path.Combine(DataDirectory, "vorbereitet");

    public static AppPaths ForCurrentUser()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create);
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrWhiteSpace(local) || !Path.IsPathFullyQualified(local)) throw new InvalidOperationException("Windows liefert keinen gültigen Ordner für Programmdaten.");
        if (string.IsNullOrWhiteSpace(documents) || !Path.IsPathFullyQualified(documents)) throw new InvalidOperationException("Windows liefert keinen gültigen Dokumente-Ordner.");
        return new AppPaths(Path.Combine(local, Platform.AppIdentity.Id), Path.Combine(documents, "Releases"));
    }

    /// <summary>Gewählter Ablageort oder die Vorgabe.</summary>
    public string ResolveReleaseRoot(Settings settings) =>
        string.IsNullOrWhiteSpace(settings.ReleaseRoot) ? DefaultReleaseRoot : Path.GetFullPath(settings.ReleaseRoot);
}
