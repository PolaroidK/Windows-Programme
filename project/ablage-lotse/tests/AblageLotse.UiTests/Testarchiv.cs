using System.Diagnostics;
using AblageLotse.Core;

namespace AblageLotse.UiTests;

/// <summary>
/// Synthetisches Archiv und Profil je Oberflächentest unter build/ablage-lotse/ui-test/.
/// Ältere Läufe werden beim nächsten Start entfernt; Vorschaubilder entstehen nur auf ausdrücklichen Wunsch.
/// </summary>
internal static class Testarchiv
{
    private static readonly string area = Area();
    private static readonly string run = Run();

    /// <summary>Ordner für Vorschaubilder, gesetzt von tools/capture.ps1; sonst landen Aufnahmen im temporären Profil.</summary>
    public static string? PreviewDirectory => Environment.GetEnvironmentVariable("ABLAGELOTSE_VORSCHAU") is { Length: > 0 } path ? Path.GetFullPath(path) : null;

    public static string ImagePath(string profile, string name)
    {
        var directory = PreviewDirectory ?? profile;
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, name + ".png");
    }

    public static (string Repository, string Profile) Create()
    {
        var root = Path.Combine(run, Guid.NewGuid().ToString("N")[..8]);
        string repository = Path.Combine(root, "archiv"), profile = Path.Combine(root, "profil");
        Directory.CreateDirectory(repository); Directory.CreateDirectory(profile);
        Git(repository, "init", "-b", "main");
        foreach (var name in ArchiveAreas.All) Directory.CreateDirectory(Path.Combine(repository, name));
        Write(repository, "Radio/SPCast-AutoDJ-Hilfe.md", "# Handbuch zum Nachschlagen. Synthetisches Beispiel.");
        Write(repository, "Knuddels/Checkliste.md", "# Wiederverwendbare Checkliste");
        Write(repository, "Eingang/Notiz.json", "{\"beispiel\":true}");
        for (int i = 1; i <= 35; i++) Write(repository, $"Knuddels/Radio/Sendung/Sendungsplan-{i:D2}.md", "# Synthetische Sendungsvorlage");
        Directory.CreateDirectory(Path.Combine(repository, "Knuddels/Radio/Gestaltung"));
        File.Copy(Path.Combine(ProductRoot(), "src/AblageLotse.App/Assets/logo.png"), Path.Combine(repository, "Knuddels/Radio/Logo-Beispiel.png"));
        Write(repository, "AblageLotse/Programm.cs", "// Gehört nicht in die Archivansicht.");
        return (repository, profile);
    }

    private static void Write(string root, string relative, string text)
    {
        var path = Path.Combine(root, relative); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, text);
    }

    private static void Git(string root, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Git konnte nicht gestartet werden.");
        process.StandardOutput.ReadToEnd(); var error = process.StandardError.ReadToEnd(); process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException("Testarchiv konnte nicht vorbereitet werden: " + error);
    }

    private static string Area()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current != null && !(current.Name == "ablage-lotse" && current.Parent?.Name == "build")) current = current.Parent;
        return current?.FullName ?? throw new InvalidOperationException("Testausgabe liegt nicht unter build/ablage-lotse/.");
    }

    private static string ProductRoot() => Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(area)!)!, "project", "ablage-lotse");

    private static string Run()
    {
        var data = Path.Combine(area, "ui-test");
        if (Directory.Exists(data))
            foreach (var stale in Directory.EnumerateDirectories(data).Where(d => Directory.GetLastWriteTimeUtc(d) < DateTime.UtcNow.AddMinutes(-10)))
            {
                try
                {
                    foreach (var file in Directory.EnumerateFiles(stale, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
                        File.SetAttributes(file, FileAttributes.Normal);
                    Directory.Delete(stale, true);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        var path = Path.Combine(data, Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(path);
        return path;
    }
}
