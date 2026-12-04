using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Archivgrenzen und Trennung vom Programm-Repository.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "archiv")]
public sealed class ArchivTests
{
    [Fact(DisplayName = "Programm-Repository bleibt vom verbundenen Datenarchiv getrennt")]
    public async Task ProgrammRepositoryBleibtVomVerbundenenDatenarchivGetrennt()
    {
        var data = NewArchive("separate-data");
        File.WriteAllText(data.Resolve("Knuddels/Notiz.txt"), "Synthetische private Ablage");
        var program = NewDirectory("separate-program"); Directory.CreateDirectory(Path.Combine(program, ".git"));
        foreach (var name in new[] { "AblageLotse.App", "AblageLotse.Core" })
        {
            var folder = Path.Combine(program, "project", "src", name); Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, name + ".csproj"), "<Project />");
        }
        Directory.CreateDirectory(Path.Combine(program, "Beispiele"));
        Pruefe(ArchiveRepository.IsProgramRepository(program) && !ArchiveRepository.IsProgramRepository(data.Root));
        await Abgelehnt<InvalidDataException>(() => { _ = new ArchiveRepository(program); return Done(); });
        Pruefe(new ArchiveRepository(data.Root).Scan().Single().RelativePath == "Knuddels/Notiz.txt");
        Pruefe(!Directory.Exists(Path.Combine(program, "Eingang")));
    }

    [Fact(DisplayName = "Pfadgrenzen und ausgeschlossene Programmdateien")]
    public async Task PfadgrenzenUndAusgeschlosseneProgrammdateien()
    {
        var archive = NewArchive("paths"); Directory.CreateDirectory(Path.Combine(archive.Root, "AblageLotse")); File.WriteAllText(Path.Combine(archive.Root, "AblageLotse", "Programm.cs"), "code");
        Pruefe(archive.Scan().Count == 0);
        foreach (var path in new[] { "AblageLotse/Datei", "Radio/../../Extern.txt", "Radio/../AblageLotse/X" })
            await Abgelehnt<InvalidDataException>(() => { archive.Resolve(path); return Done(); });
    }

    [Fact(DisplayName = "Junctions werden nicht verfolgt")]
    public async Task JunctionsWerdenNichtVerfolgt()
    {
        var archive = NewArchive("links"); var outside = NewDirectory("outside");
        var link = Path.Combine(archive.Root, "Radio", "Link");
        var service = new GitService(archive.Root);
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe") { Arguments = $"/c mklink /J \"{link}\" \"{outside}\"", UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true })!;
        await process.WaitForExitAsync(); Pruefe(process.ExitCode == 0, "Test-Junction konnte nicht angelegt werden");
        await Abgelehnt<IOException>(() => { archive.Resolve("Radio/Link/Fremd.txt"); return Done(); });
        await Abgelehnt<IOException>(() => archive.CreateFolderAsync("Radio/Link", "Neu"));
        await Abgelehnt<IOException>(() => archive.MoveEntriesAsync(["Radio/Link"], "Knuddels"));
        await archive.CreateFolderAsync("Radio", "MitLink");
        Directory.Move(link, archive.Resolve("Radio/MitLink/Link"));
        await Abgelehnt<IOException>(() => archive.MoveEntriesAsync(["Radio/MitLink"], "Knuddels"));
        Pruefe(!Directory.EnumerateFileSystemEntries(outside).Any());
        Pruefe(archive.Scan().Count == 0);
    }
}
