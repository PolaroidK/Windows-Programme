using System.Security.Cryptography;
using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Verschieben, Drag-and-drop und Umbenennen.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "verschieben")]
public sealed class VerschiebenTests
{
    [Fact(DisplayName = "Direktes Verschieben erhält mehrere Dateien und ihre Namen")]
    public async Task DirektesVerschiebenErhaeltMehrereDateienUndIhreNamen()
    {
        var archive = NewArchive("drop-files");
        await archive.CreateFolderAsync("Knuddels", "MischWerk");
        File.WriteAllBytes(archive.Resolve("Knuddels/Freigestellt.png"), [1, 2, 3]);
        File.WriteAllBytes(archive.Resolve("Radio/Grüße März.bin"), [4, 5, 6]);
        var moved = await archive.MoveEntriesAsync(["Knuddels/Freigestellt.png", "Radio/Grüße März.bin"], "Knuddels/MischWerk");
        Pruefe(moved.Count == 2 && File.ReadAllBytes(archive.Resolve(moved[0])).SequenceEqual(new byte[] { 1, 2, 3 }));
        Pruefe(moved[1] == "Knuddels/MischWerk/Grüße März.bin" && File.ReadAllBytes(archive.Resolve(moved[1])).SequenceEqual(new byte[] { 4, 5, 6 }));
        Pruefe(!File.Exists(archive.Resolve("Knuddels/Freigestellt.png")) && archive.Scan().Count == 2);
    }

    [Fact(DisplayName = "Ordnerwechsel erhält Unterbaum, leere Ordner und README-Verweise")]
    public async Task OrdnerwechselErhaeltUnterbaumLeereOrdnerUndREADMEVerweise()
    {
        var archive = NewArchive("drop-tree");
        await archive.CreateFolderAsync("Radio", "Grüße");
        await archive.CreateFolderAsync("Radio/Grüße", "Leer");
        File.WriteAllBytes(archive.Resolve("Radio/Grüße/Bild.bin"), [7, 8, 9]);
        File.WriteAllText(archive.Resolve("Radio/Extern.md"), "Außerhalb");
        File.WriteAllText(archive.Resolve("Radio/Grüße/README.md"), "[Bild](Bild.bin) [Extern](../Extern.md) [Web](https://example.invalid/) [Mail](mailto:test@example.invalid)");
        File.WriteAllText(Path.Combine(archive.Root, "README.md"), "[Ordner](Radio/Gr%C3%BC%C3%9Fe) [Bild](Radio/Gr%C3%BC%C3%9Fe/Bild.bin#bild)");
        await archive.MoveEntriesAsync(["Radio/Grüße", "Radio/Grüße/Bild.bin"], "Knuddels");
        Pruefe(File.ReadAllBytes(archive.Resolve("Knuddels/Grüße/Bild.bin")).SequenceEqual(new byte[] { 7, 8, 9 }));
        Pruefe(archive.ScanDirectories().Contains("Knuddels/Grüße/Leer") && !Directory.Exists(Path.Combine(archive.Root, "Radio/Grüße")));
        Pruefe(File.ReadAllText(archive.Resolve("Knuddels/Grüße/README.md")) == "[Bild](Bild.bin) [Extern](../../Radio/Extern.md) [Web](https://example.invalid/) [Mail](mailto:test@example.invalid)");
        Pruefe(File.ReadAllText(Path.Combine(archive.Root, "README.md")) == "[Ordner](Knuddels/Gr%C3%BC%C3%9Fe) [Bild](Knuddels/Gr%C3%BC%C3%9Fe/Bild.bin#bild)");
    }

    [Fact(DisplayName = "Drag-Ziele schützen Hauptbereiche und eigene Unterordner")]
    public async Task DragZieleSchuetzenHauptbereicheUndEigeneUnterordner()
    {
        foreach (var pair in new[] { ("Knuddels", "Radio"), ("Knuddels/MischWerk", "Knuddels/MischWerk"), ("Knuddels/MischWerk", "Knuddels/MischWerk/Unterordner"), ("AblageLotse/project", "Radio"), ("Radio/../AblageLotse", "Knuddels"), ("Radio/Datei", ".git"), ("Radio/Datei", "Radio/.git"), ("Radio/Datei", ""), ("Radio/.ablagelotse-folder", "Knuddels") })
            await Abgelehnt<InvalidDataException>(() => { ArchiveMoves.Plan([pair.Item1], pair.Item2); return Done(); });
        Pruefe(ArchiveMoves.Plan(["Radio/Grüße.txt"], "Radio").Length == 0);
        Pruefe(ArchiveMoves.Plan(["Radio/A", "Radio/A/B.md", "Radio/A"], "Knuddels").Length == 1);
    }

    [Fact(DisplayName = "Verschiebekonflikte werden vor der ersten Änderung erkannt")]
    public async Task VerschiebekonflikteWerdenVorDerErstenAenderungErkannt()
    {
        var archive = NewArchive("drop-conflicts");
        await archive.CreateFolderAsync("Knuddels", "Ziel");
        File.WriteAllText(archive.Resolve("Radio/Frei.txt"), "Frei");
        File.WriteAllText(archive.Resolve("Radio/Belegt.txt"), "Quelle");
        File.WriteAllText(archive.Resolve("Knuddels/Ziel/Belegt.txt"), "Ziel");
        await Abgelehnt<IOException>(() => archive.MoveEntriesAsync(["Radio/Frei.txt", "Radio/Belegt.txt"], "Knuddels/Ziel"));
        Pruefe(File.Exists(archive.Resolve("Radio/Frei.txt")) && File.ReadAllText(archive.Resolve("Radio/Belegt.txt")) == "Quelle");
        Pruefe(!File.Exists(archive.Resolve("Knuddels/Ziel/Frei.txt")) && File.ReadAllText(archive.Resolve("Knuddels/Ziel/Belegt.txt")) == "Ziel");
        await archive.CreateFolderAsync("Radio", "Ordner"); await archive.CreateFolderAsync("Knuddels/Ziel", "Ordner");
        await Abgelehnt<IOException>(() => archive.MoveEntriesAsync(["Radio/Ordner"], "Knuddels/Ziel"));
        File.WriteAllText(archive.Resolve("Knuddels/Frei.txt"), "Zweite Quelle");
        await Abgelehnt<IOException>(() => archive.MoveEntriesAsync(["Radio/Frei.txt", "Knuddels/Frei.txt"], "Knuddels/Ziel"));
    }

    [Fact(DisplayName = "Fehler während einer Mehrfachverschiebung nimmt erledigte Schritte zurück")]
    public async Task FehlerWaehrendEinerMehrfachverschiebungNimmtErledigteSchritteZurueck()
    {
        var archive = NewArchive("drop-rollback");
        File.WriteAllText(archive.Resolve("Radio/A.txt"), "A"); File.WriteAllText(archive.Resolve("Radio/B.txt"), "B");
        using var locked = new FileStream(archive.Resolve("Radio/B.txt"), FileMode.Open, FileAccess.Read, FileShare.Read);
        await Abgelehnt<IOException>(() => archive.MoveEntriesAsync(["Radio/A.txt", "Radio/B.txt"], "Knuddels"));
        Pruefe(File.ReadAllText(archive.Resolve("Radio/A.txt")) == "A" && File.Exists(archive.Resolve("Radio/B.txt")));
        Pruefe(!File.Exists(archive.Resolve("Knuddels/A.txt")) && !File.Exists(archive.Resolve("Knuddels/B.txt")));
    }

    [Fact(DisplayName = "Fehler beim Nachführen von Verweisen nimmt den Ordnerwechsel zurück")]
    public async Task FehlerBeimNachfuehrenVonVerweisenNimmtDenOrdnerwechselZurueck()
    {
        var archive = NewArchive("drop-link-rollback"); await archive.CreateFolderAsync("Radio", "Thema");
        var overview = Path.Combine(archive.Root, "README.md"); File.WriteAllText(overview, "[Thema](Radio/Thema)");
        using var locked = new FileStream(overview, FileMode.Open, FileAccess.Read, FileShare.Read);
        await Abgelehnt<IOException>(() => archive.MoveEntriesAsync(["Radio/Thema"], "Knuddels"));
        Pruefe(Directory.Exists(Path.Combine(archive.Root, "Radio/Thema")) && !Directory.Exists(Path.Combine(archive.Root, "Knuddels/Thema")));
        Pruefe(File.ReadAllText(overview) == "[Thema](Radio/Thema)");
    }

    [Fact(DisplayName = "Abbruch und veraltete Drag-Auswahl verändern keine Quellen")]
    public async Task AbbruchUndVeralteteDragAuswahlVeraendernKeineQuellen()
    {
        var archive = NewArchive("drop-cancel"); File.WriteAllText(archive.Resolve("Radio/Original.txt"), "Original");
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Abgelehnt<OperationCanceledException>(() => archive.MoveEntriesAsync(["Radio/Original.txt"], "Knuddels", cancellation.Token));
        await Abgelehnt<FileNotFoundException>(() => archive.MoveEntriesAsync(["Radio/Original.txt", "Radio/Entfernt.txt"], "Knuddels"));
        await Abgelehnt<DirectoryNotFoundException>(() => archive.MoveEntriesAsync(["Radio/Original.txt"], "Knuddels/Entfernt"));
        Pruefe(File.ReadAllText(archive.Resolve("Radio/Original.txt")) == "Original" && archive.Scan().Count == 1);
    }

    [Fact(DisplayName = "Verschieben und Markdown-Verweise nachführen")]
    public async Task VerschiebenUndMarkdownVerweiseNachfuehren()
    {
        var archive = NewArchive("move"); Directory.CreateDirectory(archive.Resolve("Eingang"));
        File.WriteAllText(archive.Resolve("Eingang/Hilfe.md"), "Handbuch");
        File.WriteAllText(Path.Combine(archive.Root, "README.md"), "[Hilfe](Eingang/Hilfe.md)");
        File.WriteAllText(archive.Resolve("Eingang/README.md"), "[Hilfe](Hilfe.md)");
        var before = SHA256.HashData(File.ReadAllBytes(archive.Resolve("Eingang/Hilfe.md")));
        var destination = await archive.MoveAsync(archive.Scan().Single(f => f.Name == "Hilfe.md"), "Radio", "Radio");
        Pruefe(destination == "Radio/Radio/Hilfe.md"); Pruefe(!File.Exists(archive.Resolve("Eingang/Hilfe.md")));
        Pruefe(SHA256.HashData(File.ReadAllBytes(archive.Resolve(destination))).SequenceEqual(before));
        Pruefe(File.ReadAllText(Path.Combine(archive.Root, "README.md")).Contains("Radio/Radio/Hilfe.md"));
        Pruefe(File.ReadAllText(archive.Resolve("Eingang/README.md")).Contains("../Radio/Radio/Hilfe.md"));
    }

    [Fact(DisplayName = "Verschiebekonflikt erhält beide Dateien")]
    public async Task VerschiebekonfliktErhaeltBeideDateien()
    {
        var archive = NewArchive("move-conflict"); Directory.CreateDirectory(archive.Resolve("Eingang")); File.WriteAllText(archive.Resolve("Eingang/Datei.txt"), "eins"); File.WriteAllText(archive.Resolve("Radio/Datei.txt"), "zwei");
        await Abgelehnt<IOException>(() => archive.MoveAsync(archive.Scan().First(f => f.Area == "Eingang"), "Radio", ""));
        Pruefe(archive.Scan().Count == 2);
    }

    [Fact(DisplayName = "Verschieben legt fehlende Ziele nur ausdrücklich an")]
    public async Task VerschiebenLegtFehlendeZieleNurAusdruecklichAn()
    {
        var archive = NewArchive("move-create"); Directory.CreateDirectory(archive.Resolve("Eingang")); File.WriteAllText(archive.Resolve("Eingang/A.md"), "a");
        await Abgelehnt<DirectoryNotFoundException>(() => archive.MoveEntriesAsync(["Eingang/A.md"], "Radio/Neu/Tief"));
        await archive.MoveEntriesAsync(["Eingang/A.md"], "Radio/Neu/Tief", createTarget: true); Pruefe(File.Exists(archive.Resolve("Radio/Neu/Tief/A.md")));
    }

    [Fact(DisplayName = "Umbenennen erhält Unterbaum, Hauptthemen und README-Verweise")]
    public async Task UmbenennenErhaeltUnterbaumHauptthemenUndREADMEVerweise()
    {
        var archive = NewArchive("rename"); await archive.CreateFolderAsync("Knuddels", "Bilder");
        File.WriteAllText(archive.Resolve("Knuddels/Bilder/Grüße.md"), "Original");
        File.WriteAllText(Path.Combine(archive.Root, "README.md"), "[Bild](Knuddels/Bilder/Gr%C3%BC%C3%9Fe.md)");
        var target = await archive.RenameEntryAsync("Knuddels/Bilder", "Bilder März");
        Pruefe(target == "Knuddels/Bilder März" && File.ReadAllText(archive.Resolve(target + "/Grüße.md")) == "Original");
        Pruefe(File.ReadAllText(Path.Combine(archive.Root, "README.md")).Contains("Bilder%20M%C3%A4rz"));
        await archive.RenameEntryAsync(target + "/Grüße.md", "Neue Grüße.md");
        Pruefe(File.ReadAllText(archive.Resolve(target + "/Neue Grüße.md")) == "Original");
        await archive.RenameEntryAsync("Knuddels", "Meine Knuddels-Sammlung");
        Pruefe(!archive.Areas.Contains("Knuddels") && archive.Areas.Contains("Meine Knuddels-Sammlung"));
        Pruefe(File.ReadAllText(archive.Resolve("Meine Knuddels-Sammlung/Bilder März/Neue Grüße.md")) == "Original");
        foreach (var name in new[] { "Eingang", "Archiv" }) await Abgelehnt<InvalidDataException>(() => archive.RenameEntryAsync(name, "Neu"));
    }

    [Fact(DisplayName = "Umbenennungen überschreiben nichts und rollen fehlgeschlagene Verweise zurück")]
    public async Task UmbenennungenUeberschreibenNichtsUndRollenFehlgeschlageneVerweiseZurueck()
    {
        var archive = NewArchive("rename-rollback");
        File.WriteAllText(archive.Resolve("Knuddels/Alt.md"), "Original"); File.WriteAllText(archive.Resolve("Knuddels/Belegt.md"), "Vorhanden");
        await Abgelehnt<IOException>(() => archive.RenameEntryAsync("Knuddels/Alt.md", "Belegt.md"));
        await Abgelehnt<InvalidDataException>(() => archive.RenameEntryAsync("Knuddels/Alt.md", "../Extern.md"));
        File.WriteAllText(Path.Combine(archive.Root, "README.md"), "[Alt](Knuddels/Alt.md)");
        using var locked = new FileStream(Path.Combine(archive.Root, "README.md"), FileMode.Open, FileAccess.Read, FileShare.Read);
        await Abgelehnt<IOException>(() => archive.RenameEntryAsync("Knuddels/Alt.md", "Neu.md"));
        Pruefe(File.ReadAllText(archive.Resolve("Knuddels/Alt.md")) == "Original" && !File.Exists(archive.Resolve("Knuddels/Neu.md")));
    }
}
