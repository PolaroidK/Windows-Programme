using System.IO;

namespace UpdateChecker.Services;

/// <summary>
/// Übernimmt beim ersten Start den Datenordner unter dem bisherigen Namen in den Ordner der Kennung
/// de.solvex.&lt;name&gt; und räumt den alten Ordner danach auf. Hat der neue Ordner bereits Dateien, bleibt alles
/// unverändert. Scheitert die Übernahme, arbeitet das Programm mit dem bisherigen Ordner weiter; nichts geht verloren.
/// </summary>
public static class LegacyDataMigration
{
    /// <returns>Der zu verwendende Datenordner.</returns>
    public static string Migrate(string legacyDirectory, string targetDirectory)
    {
        if (!Directory.Exists(legacyDirectory) || HasFiles(targetDirectory)) return targetDirectory;
        var staging = targetDirectory + ".uebernahme";
        try
        {
            // Nur leere Ordner (etwa vom Installer angelegt) werden ersetzt.
            if (Directory.Exists(targetDirectory)) Directory.Delete(targetDirectory, recursive: true);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(targetDirectory))!);
            try
            {
                Directory.Move(legacyDirectory, targetDirectory);
                return targetDirectory;
            }
            catch (IOException)
            {
                // Anderes Laufwerk oder geöffnete Datei: vollständig kopieren, dann umbenennen, dann alten Ordner entfernen.
                if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
                Copy(legacyDirectory, staging);
                Directory.Move(staging, targetDirectory);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            if (Directory.Exists(staging)) TryDelete(staging);
            return HasFiles(targetDirectory) ? targetDirectory : legacyDirectory;
        }
        TryDelete(legacyDirectory);
        return targetDirectory;
    }

    private static bool HasFiles(string directory) =>
        Directory.Exists(directory) && Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Any();

    private static void Copy(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
        }
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, Path.Combine(destination, Path.GetRelativePath(source, file)));
        }
    }

    private static void TryDelete(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Aufräumen ist bestmöglich; die übernommenen Daten liegen bereits am neuen Ort.
        }
    }
}
