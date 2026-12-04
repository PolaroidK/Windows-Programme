using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Hilfen für eine gleichmäßige Ordnung: Zugänge oben, Projektunterordner, Bildvorschläge und Namenshinweise.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "archiv")]
public sealed class OrdnungTests
{
    [Fact(DisplayName = "Seitenleiste zeigt Zugänge fest oben und Archiv unten")]
    public void SeitenleisteZeigtZugaengeObenUndArchivUnten() =>
        Assert.Equal(["Zugänge", "Android", "GitHub", "Knuddels", "Radio", "Archiv"], ArchiveAreas.SidebarOrder(["Radio", "Archiv", "Eingang", "Knuddels", "Zugänge", "GitHub", "Android"]));

    [Theory(DisplayName = "Bildvorschlag nur bei vorhandenem Unterordner Bilder")]
    [InlineData("Knuddels/MischWerk", "Knuddels/MischWerk/Bilder")]
    [InlineData("Knuddels/Hall of Games", "Knuddels/Hall of Games/Bilder")]
    [InlineData("Radio", null)]
    [InlineData("Knuddels/MischWerk/Bilder", null)]
    [InlineData("Eingang", null)]
    [InlineData("Zugänge", null)]
    [InlineData("", null)]
    public void BildvorschlagNurBeiVorhandenemUnterordner(string folder, string? expected)
    {
        var existing = new HashSet<string>(["Knuddels/MischWerk/Bilder", "Knuddels/Hall of Games/Bilder", "Knuddels/MischWerk/Bilder/Bilder", "Eingang/Bilder", "Zugänge/Bilder"], StringComparer.OrdinalIgnoreCase);
        Assert.Equal(expected, ArchiveAreas.ImageFolderFor(folder, existing.Contains));
    }

    [Theory(DisplayName = "Statuswörter im Ordnernamen werden erkannt, ähnliche Wörter nicht")]
    [InlineData("Spiele Prompts (offen)", "offen")]
    [InlineData("Logo final", "final")]
    [InlineData("NEU Entwürfe", "neu")]
    [InlineData("Alt-Bestand", "alt")]
    [InlineData("Neue Ablage", null)]
    [InlineData("Neuer Ordner", null)]
    [InlineData("Altenpflege", null)]
    [InlineData("Spielideen", null)]
    public void StatuswoerterWerdenErkannt(string name, string? expected) => Assert.Equal(expected, ArchiveAreas.StatusWord(name));

    [Fact(DisplayName = "Projektunterordner Bilder und Prompts lassen sich wie jeder Ordner anlegen")]
    public async Task ProjektunterordnerLassenSichAnlegen()
    {
        var archive = NewArchive("project-folders");
        var project = await archive.CreateFolderAsync("Knuddels", "Neues Spiel");
        foreach (var subfolder in ArchiveAreas.ProjectSubfolders) await archive.CreateFolderAsync(project, subfolder);
        Pruefe(ArchiveAreas.ProjectSubfolders.SequenceEqual(["Bilder", "Prompts"]));
        Pruefe(Directory.Exists(archive.Resolve("Knuddels/Neues Spiel/Bilder")) && Directory.Exists(archive.Resolve("Knuddels/Neues Spiel/Prompts")));
        Pruefe(archive.ScanDirectories().Contains("Knuddels/Neues Spiel/Prompts"), "Leere Unterordner fehlen in der Ansicht");
    }
}
