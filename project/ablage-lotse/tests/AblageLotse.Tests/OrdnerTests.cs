using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Anlage von Ordnern und Hauptthemen.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "ordner")]
public sealed class OrdnerTests
{
    [Fact(DisplayName = "Neue Ordner erhalten Unicode und bleiben leer sichtbar")]
    public async Task NeueOrdnerErhaltenUnicodeUndBleibenLeerSichtbar()
    {
        var archive = NewArchive("new-folder");
        var parent = await archive.CreateFolderAsync("Knuddels", "Grüße März 日本語");
        var nested = await archive.CreateFolderAsync(parent, "Bilder & Größen");
        var dirs = archive.ScanDirectories();
        Pruefe(dirs.Contains(parent) && dirs.Contains(nested) && archive.Scan().Count == 0);
        Pruefe(ArchiveBrowser.List(archive.Scan(), parent, directories: dirs).Single() is { Name: "Bilder & Größen", FileCount: 0 });
        Pruefe(ArchiveBrowser.List(archive.Scan(), nested, directories: dirs).Count == 0);
        Pruefe(File.Exists(archive.Resolve(nested + "/.ablagelotse-folder")));
        Pruefe((File.GetAttributes(archive.Resolve(nested + "/.ablagelotse-folder")) & FileAttributes.Hidden) != 0);
    }

    [Fact(DisplayName = "Eingang und Archiv funktionieren ohne vorhandene Ordner")]
    public async Task EingangUndArchivOhneVorhandeneOrdner()
    {
        var archive = NewArchive("sonderordner");
        Pruefe(!Directory.Exists(archive.Resolve("Eingang")) && !Directory.Exists(archive.Resolve("Archiv")), "Testarchiv muss ohne Sonderordner beginnen");
        Assert.Equal("Archiv", ArchiveAreas.SidebarOrder(archive.Areas).Last());
        var top = ArchiveBrowser.List(archive.Scan(), directories: archive.ScanDirectories()).Select(e => e.RelativePath).ToArray();
        Pruefe(top.First() == "Eingang" && top.Last() == "Archiv", "Übersicht zeigt Eingang zuerst und Archiv zuletzt");
        await archive.CreateFolderAsync("Archiv", "Erledigt");
        Pruefe(archive.ScanDirectories().Contains("Archiv/Erledigt"));
        Pruefe((await archive.ImportAsync(Source("Neu.txt", [1]), new("Eingang", "", "Test"))).Success && File.Exists(archive.Resolve("Eingang/Neu.txt")));
        Pruefe(!File.Exists(archive.Resolve("Eingang/.ablagelotse-folder")), "Befüllte Sonderordner erhalten keine Markierung");
        Assert.Empty(await WindowsRecycleBin.ListAreasAsync(archive.Root));
    }

    [Fact(DisplayName = "Neue Ordner weisen ungültige Namen und fremde Ziele ab")]
    public async Task NeueOrdnerWeisenUngueltigeNamenUndFremdeZieleAb()
    {
        var archive = NewArchive("folder-boundaries");
        foreach (var name in new[] { "", " ", ".", "..", "A/B", "A\\B", "A:Stream", "Grüße?", "CON", "NUL.txt", "Ende.", "Ende ", ".git", ".GIT", ".ablagelotse-folder" })
            await Abgelehnt<InvalidDataException>(() => archive.CreateFolderAsync("Radio", name));
        foreach (var parent in new[] { "AblageLotse", ".git", "Radio/../AblageLotse", "C:/Extern", "Radio/.git", "Radio/.ablagelotse-intern" })
            await Abgelehnt<InvalidDataException>(() => archive.CreateFolderAsync(parent, "Neu"));
        await Abgelehnt<DirectoryNotFoundException>(() => archive.CreateFolderAsync("Radio/Entfernt", "Neu"));
        Pruefe(archive.ScanDirectories().Count == 0 && archive.Scan().Count == 0);
    }

    [Fact(DisplayName = "Vorhandene leere Ordnermarker werden im Explorer verborgen")]
    public Task VorhandeneLeereOrdnermarkerWerdenImExplorerVerborgen()
    {
        var archive = NewArchive("folder-hidden");
        Directory.CreateDirectory(archive.Resolve("Knuddels/Thema"));
        var marker = archive.Resolve("Knuddels/Thema/.ablagelotse-folder"); File.WriteAllText(marker, "");
        Pruefe((File.GetAttributes(marker) & FileAttributes.Hidden) == 0);
        archive.Scan(); Pruefe((File.GetAttributes(marker) & FileAttributes.Hidden) != 0 && new FileInfo(marker).Length == 0);
        File.SetAttributes(marker, File.GetAttributes(marker) & ~FileAttributes.Hidden);
        File.WriteAllText(marker, "Fremder Inhalt");
        archive.Scan(); Pruefe((File.GetAttributes(marker) & FileAttributes.Hidden) == 0 && File.ReadAllText(marker) == "Fremder Inhalt");
        return Done();
    }

    [Fact(DisplayName = "Neue Ordner überschreiben nichts, auch bei gleichzeitiger Anlage")]
    public async Task NeueOrdnerUeberschreibenNichtsAuchBeiGleichzeitigerAnlage()
    {
        var archive = NewArchive("folder-conflict");
        File.WriteAllText(archive.Resolve("Radio/Belegt"), "Original");
        await Abgelehnt<IOException>(() => archive.CreateFolderAsync("Radio", "Belegt"));
        Directory.CreateDirectory(archive.Resolve("Radio/Vorhanden"));
        await Abgelehnt<IOException>(() => archive.CreateFolderAsync("Radio", "Vorhanden"));
        Pruefe(!Directory.EnumerateFiles(Path.Combine(archive.Root, "Radio/Vorhanden")).Any());
        var attempts = Enumerable.Range(0, 2).Select(async _ => { try { await archive.CreateFolderAsync("Radio", "Gleichzeitig"); return true; } catch (IOException) { return false; } });
        Pruefe((await Task.WhenAll(attempts)).Count(success => success) == 1);
        Pruefe(File.ReadAllText(archive.Resolve("Radio/Belegt")) == "Original");
        Pruefe(!Directory.EnumerateDirectories(archive.Root, ".ablagelotse-*").Any());
    }

    [Fact(DisplayName = "Abgebrochene Ordneranlage hinterlässt keinen Ordner")]
    public async Task AbgebrocheneOrdneranlageHinterlaesstKeinenOrdner()
    {
        var archive = NewArchive("folder-cancel"); using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Abgelehnt<OperationCanceledException>(() => archive.CreateFolderAsync("Radio", "Abgebrochen", cancellation.Token));
        Pruefe(archive.ScanDirectories().Count == 0 && !Directory.EnumerateDirectories(archive.Root, ".ablagelotse-*").Any());
    }

    [Fact(DisplayName = "Neue Hauptthemen sind sichtbar, durchsuchbar und gegen Verwaltungsziele begrenzt")]
    public async Task NeueHauptthemenSindSichtbarDurchsuchbarUndGegenVerwaltungszieleBegrenzt()
    {
        var archive = NewArchive("topics");
        var topic = await archive.CreateFolderAsync("", "Steuern März");
        File.WriteAllText(archive.Resolve(topic + "/Beleg.md"), "Synthetischer Beleg");
        Pruefe(archive.Areas.Contains(topic));
        Pruefe(ArchiveBrowser.List(archive.Scan(), directories: archive.ScanDirectories()).Any(e => e.RelativePath == topic));
        foreach (var reserved in new[] { "AblageLotse", ".github", ".git", "build", "project" })
            await Abgelehnt<InvalidDataException>(() => archive.CreateFolderAsync("", reserved));
        Pruefe(archive.Scan().Single().Area == topic);
    }
}
