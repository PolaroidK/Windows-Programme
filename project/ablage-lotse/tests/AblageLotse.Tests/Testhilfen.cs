using AblageLotse.Core;
using Xunit;

namespace AblageLotse.Tests;

/// <summary>Kategorien der Teststufen; Funktionstests tragen „Funktion:&lt;einheit&gt;“ nach testplan.json.</summary>
public static class Kategorie
{
    public const string Name = "Category";
    public const string Grundtest = "Grundtest";
    public const string Funktion = "Funktion:";
}

/// <summary>
/// Synthetische Archive und lokale Git-Gegenstellen der Fachtests. Alle Daten liegen in einem eigenen
/// Laufordner unter build/ablage-lotse/test-data/ und werden am Ende des Testlaufs entfernt.
/// </summary>
internal static class Testhilfen
{
    public static string Wurzel { get; } = Laufordner();

    /// <summary>Pfad des gebauten Dokumentlesers derselben Konfiguration.</summary>
    public static string LeserPfad
    {
        get
        {
            // Ausgabe: build/ablage-lotse/bin/AblageLotse.Tests/<Konfiguration>/net10.0-windows/
            var framework = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
            var configuration = framework.Parent!; var bin = configuration.Parent!.Parent!;
            var reader = Path.Combine(bin.FullName, "AblageLotse.Reader", configuration.Name, framework.Name, "win-x64", "AblageLotse.Reader.exe");
            return File.Exists(reader) ? reader : throw new FileNotFoundException("Der Dokumentleser ist nicht gebaut.", reader);
        }
    }

    private static string Laufordner()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current != null && !(current.Name == "ablage-lotse" && current.Parent?.Name == "build")) current = current.Parent;
        var area = current?.FullName ?? throw new InvalidOperationException("Testausgabe liegt nicht unter build/ablage-lotse/.");
        var data = Path.Combine(area, "test-data");
        // Der Testhost beendet sich nicht immer regulär; ältere Läufe werden deshalb beim nächsten Start entfernt.
        if (Directory.Exists(data))
            foreach (var stale in Directory.EnumerateDirectories(data).Where(d => Directory.GetLastWriteTimeUtc(d) < DateTime.UtcNow.AddMinutes(-10)))
                Entfernen(stale);
        var run = Path.Combine(data, Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(run);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Entfernen(run);
        return run;
    }

    private static void Entfernen(string run)
    {
        try
        {
            // Git legt Objektdateien schreibgeschützt an.
            foreach (var file in Directory.EnumerateFiles(run, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
                File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(run, true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static void Pruefe(bool condition, string message = "Erwartung nicht erfüllt") => Assert.True(condition, message);
    public static Task Abgelehnt<T>(Func<Task> action) where T : Exception => Assert.ThrowsAnyAsync<T>(action);
    public static Task Done() => Task.CompletedTask;

    public static string NewDirectory(string name)
    {
        var path = Path.Combine(Wurzel, name + "-" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(path); return path;
    }

    public static ArchiveRepository NewArchive(string name)
    {
        var root = NewDirectory(name); Directory.CreateDirectory(Path.Combine(root, ".git"));
        // Eingang und Archiv sind feste, bei Bedarf angelegte Sonderordner; ein frischer Klon enthält sie leer nicht.
        foreach (var area in ArchiveAreas.All.Except(["Eingang", "Archiv"])) Directory.CreateDirectory(Path.Combine(root, area));
        return new(root);
    }

    public static string Source(string name, byte[] bytes)
    {
        var dir = NewDirectory("source"); var path = Path.Combine(dir, name); File.WriteAllBytes(path, bytes); return path;
    }

    public static async Task<string> Git(GitService service, params string[] arguments)
    {
        var result = await service.RunAsync(arguments);
        if (result.ExitCode != 0) throw new InvalidOperationException("Test-Git fehlgeschlagen: " + result.Error);
        return result.Output.Trim();
    }

    /// <summary>Zwei Klone mit gemeinsamer lokaler Gegenstelle; niemals eine echte entfernte Adresse.</summary>
    public static async Task<(GitService Mine, string MineRoot, GitService Other, string OtherRoot)> GitPair(string name)
    {
        var mineRoot = NewDirectory(name + "-mine"); var mine = new GitService(mineRoot);
        async Task Identity(GitService git) { await Git(git, "config", "user.name", "AblageLotse Test"); await Git(git, "config", "user.email", "test@example.invalid"); }
        await Git(mine, "init", "-b", "main"); await Identity(mine);
        Directory.CreateDirectory(Path.Combine(mineRoot, "Radio")); Directory.CreateDirectory(Path.Combine(mineRoot, "project"));
        foreach (var n in new[] { "Gemeinsam.md", "Grüße [1].md", "Andere.md" }) File.WriteAllText(Path.Combine(mineRoot, "Radio", n), "Ausgang");
        File.WriteAllText(Path.Combine(mineRoot, "project", "Programm.txt"), "Programm"); File.WriteAllText(Path.Combine(mineRoot, "README.md"), "Test");
        await Git(mine, "add", "."); await Git(mine, "commit", "-m", "Ausgang");
        var remote = NewDirectory(name + "-remote"); await Git(mine, "init", "--bare", "-b", "main", remote); await Git(mine, "remote", "add", "origin", remote); await Git(mine, "push", "-u", "origin", "main");
        var otherRoot = NewDirectory(name + "-other"); await Git(mine, "clone", remote, otherRoot); var other = new GitService(otherRoot); await Identity(other);
        return (mine, mineRoot, other, otherRoot);
    }

    public static async Task<bool> Unexpected(IReadOnlyList<string> paths)
    {
        await Task.Yield(); throw new InvalidOperationException("Unerwartete Rückfrage: " + string.Join(", ", paths));
    }

    public static async Task SameState(GitService a, GitService b)
    {
        Pruefe(string.IsNullOrWhiteSpace(await Git(a, "status", "--porcelain")), "Arbeitsstand ist nicht sauber");
        await b.SyncAsync(Unexpected); Pruefe(await Git(a, "rev-parse", "HEAD") == await Git(b, "rev-parse", "HEAD"), "Stände weichen ab");
    }
}
