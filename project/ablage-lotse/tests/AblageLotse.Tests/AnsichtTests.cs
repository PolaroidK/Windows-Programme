using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Übersicht, Ordneransicht, Pfade und Sortierung.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "ansicht")]
public sealed class AnsichtTests
{
    [Fact(DisplayName = "Übersicht zeigt Themen statt 183 Einzeldateien")]
    public Task UebersichtZeigtThemenStatt183Einzeldateien()
    {
        var sample = Enumerable.Range(1, 183).Select(i => new ArchiveFile("", $"Knuddels/Radio/Sendung/Plan-{i:D3}.md", "Knuddels", i, DateTime.UtcNow)).ToArray();
        var entries = ArchiveBrowser.List(sample);
        Pruefe(entries.Count == 3 && entries.All(e => e.IsDirectory));
        Pruefe(entries.Single(e => e.RelativePath == "Knuddels").FileCount == 183); return Done();
    }

    [Fact(DisplayName = "Ordneransicht zeigt nur direkte Inhalte, Ordner zuerst")]
    public Task OrdneransichtZeigtNurDirekteInhalteOrdnerZuerst()
    {
        ArchiveFile[] sample = [new("Radio/Radio/Handbuch.md", "Radio/Radio/Handbuch.md", "Radio", 12, DateTime.UtcNow), new("Radio/Notiz.json", "Radio/Notiz.json", "Radio", 5, DateTime.UtcNow), new("Radio/Radio/Tipps/Hilfe.txt", "Radio/Radio/Tipps/Hilfe.txt", "Radio", 7, DateTime.UtcNow)];
        var entries = ArchiveBrowser.List(sample, "Radio");
        Pruefe(entries.Count == 2 && entries[0] is { IsDirectory: true, Name: "Radio", FileCount: 2 } && entries[1].Name == "Notiz.json");
        entries = ArchiveBrowser.List(sample, "Radio/Radio");
        Pruefe(entries.Count == 2 && entries[0].Name == "Tipps" && entries[1].Name == "Handbuch.md"); return Done();
    }

    [Fact(DisplayName = "Bewusste Suche durchsucht nur den gewählten Teilbaum")]
    public Task BewussteSucheDurchsuchtNurDenGewaehltenTeilbaum()
    {
        ArchiveFile[] sample = [new("Radio/Radio/Handbuch.md", "Radio/Radio/Handbuch.md", "Radio", 12, DateTime.UtcNow), new("Knuddels/Handbuch.md", "Knuddels/Handbuch.md", "Knuddels", 5, DateTime.UtcNow)];
        Pruefe(ArchiveBrowser.List(sample, "Radio", "Handbuch").Single().RelativePath == "Radio/Radio/Handbuch.md");
        Pruefe(ArchiveBrowser.List(sample, "", "Handbuch").Count == 2);
        Pruefe(ArchiveBrowser.List(sample, "Radio", "Radio").Single().IsDirectory); return Done();
    }

    [Fact(DisplayName = "Leere Unterordner sind erreichbar, Programmordner bleibt getrennt")]
    public Task LeereUnterordnerSindErreichbarProgrammordnerBleibtGetrennt()
    {
        var archive = NewArchive("browser-empty");
        Directory.CreateDirectory(archive.Resolve("Radio/Leer")); Directory.CreateDirectory(Path.Combine(archive.Root, "AblageLotse", "project"));
        var dirs = archive.ScanDirectories(); Pruefe(dirs.SequenceEqual(new[] { "Radio/Leer" }));
        var entries = ArchiveBrowser.List(archive.Scan(), "Radio", directories: dirs);
        Pruefe(entries.Single() is { Name: "Leer", IsDirectory: true, FileCount: 0 });
        Pruefe(ArchiveBrowser.List(archive.Scan(), "Radio/Leer", directories: dirs).Count == 0); return Done();
    }

    [Fact(DisplayName = "Browserpfade schützen die Verwaltungsbereiche")]
    public async Task BrowserpfadeSchuetzenDieVerwaltungsbereiche()
    {
        foreach (var path in new[] { "AblageLotse", ".git", "Radio/../AblageLotse", "C:/Extern", "Radio/A/./B" })
            await Abgelehnt<InvalidDataException>(() => { ArchiveBrowser.ValidateFolder(path); return Done(); });
        Pruefe(ArchiveBrowser.ValidateFolder("Radio\\Radio") == "Radio/Radio");
        Pruefe(ArchiveBrowser.Parent("Radio/Radio") == "Radio" && ArchiveBrowser.Parent("Radio") == "");
        Pruefe(ArchiveBrowser.FriendlyPath("Radio/Radio") == "Radio › Radio");
    }

    [Fact(DisplayName = "Sortierung vergleicht Größe und Datum als Werte, Ordner zuerst")]
    public Task SortierungVergleichtGroesseUndDatumAlsWerteOrdnerZuerst()
    {
        ArchiveFile F(string n, long size, int day) => new("C:\\x\\" + n, "Radio/" + n, "Radio", size, new DateTime(2026, 1, day, 0, 0, 0, DateTimeKind.Utc));
        var list = ArchiveBrowser.List([F("a.md", 10_000_000, 9), F("b.md", 2_000_000, 30), F("c.md", 500, 10)], "Radio", directories: ["Radio/Ordner"]);
        Pruefe(string.Join("", ArchiveBrowser.Sort(list, ArchiveSort.Size, true).Select(e => e.Name)) == "Ordnera.mdb.mdc.md");
        Pruefe(string.Join("", ArchiveBrowser.Sort(list, ArchiveSort.Modified, false).Select(e => e.Name)) == "Ordnera.mdc.mdb.md");
        Pruefe(ArchiveBrowser.Filter([F("a.md", 1, 1), F("b.png", 1, 1)], "Radio", ArchiveFilter.Images, DateTime.UtcNow).Single().Name == "b.png");
        return Done();
    }
}
