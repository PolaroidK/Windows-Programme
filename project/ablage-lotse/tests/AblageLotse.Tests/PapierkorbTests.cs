using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Löschen über den Windows-Papierkorb und Wiederherstellung.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "papierkorb")]
public sealed class PapierkorbTests
{
    [Fact(DisplayName = "Ablage löschen schützt feste Bereiche, Programm und fremde Pfade")]
    public async Task AblageLoeschenSchuetztFesteBereicheProgrammUndFremdePfade()
    {
        var archive = NewArchive("delete-protection");
        Directory.CreateDirectory(archive.Resolve("Archiv")); // Ein vorhandener Sonderordner bleibt geschützt.
        foreach (var area in new[] { "", "Eingang", "eingang", "Archiv", "ARCHIV", "AblageLotse", ".git", "Knuddels/Unterordner", "../Fremd", archive.Root })
            await Abgelehnt<InvalidDataException>(() => { archive.InspectAreaDeletion(area); return Done(); });
        Pruefe(Directory.Exists(archive.Resolve("Knuddels")) && Directory.Exists(archive.Resolve("Archiv")));
        var embedded = Path.Combine(archive.Root, "Knuddels", "Projekt", ".git");
        Directory.CreateDirectory(embedded);
        await Abgelehnt<IOException>(() => { archive.InspectAreaDeletion("Knuddels"); return Done(); });
        Pruefe(Directory.Exists(embedded));
    }

    [Fact(DisplayName = "Gelöschte Ablagen bleiben nach neuem Archivzugriff direkt wiederherstellbar")]
    public async Task GeloeschteAblagenBleibenNachNeuemArchivzugriffDirektWiederherstellbar()
    {
        var archive = NewArchive("restore-reopen");
        await archive.CreateFolderAsync("", "Urlaub Grüße"); await archive.CreateFolderAsync("Urlaub Grüße", "Leer");
        File.WriteAllBytes(archive.Resolve("Urlaub Grüße/März.bin"), [0, 255, 7, 128]);
        var receipt = await archive.RecycleAreaAsync(archive.InspectAreaDeletion("Urlaub Grüße"));
        bool restored = false;
        try
        {
            var reopened = new ArchiveRepository(archive.Root);
            var entries = await WindowsRecycleBin.ListAreasAsync(reopened.Root);
            var entry = entries.Single(item => item.Name == "Urlaub Grüße");
            Pruefe(entry.DeletedAt != null);
            Pruefe(await reopened.RestoreAreaAsync(entry, entry.Name) == entry.Name); restored = true;
            Pruefe(File.ReadAllBytes(reopened.Resolve("Urlaub Grüße/März.bin")).SequenceEqual(new byte[] { 0, 255, 7, 128 }));
            Pruefe(Directory.Exists(reopened.Resolve("Urlaub Grüße/Leer")) && (await WindowsRecycleBin.ListAreasAsync(reopened.Root)).Count == 0);
        }
        finally { if (!restored && !Directory.Exists(archive.Resolve("Urlaub Grüße"))) await WindowsRecycleBin.RestoreAsync(receipt); }
    }

    [Fact(DisplayName = "Papierkorbliste trennt Archive und gleichnamige gelöschte Ablagen")]
    public async Task PapierkorblisteTrenntArchiveUndGleichnamigeGeloeschteAblagen()
    {
        var archive = NewArchive("restore-duplicates"); var foreign = NewArchive("restore-foreign");
        await archive.CreateFolderAsync("", "Reisen"); File.WriteAllText(archive.Resolve("Reisen/Notiz.txt"), "Erste Fassung");
        var first = await archive.RecycleAreaAsync(archive.InspectAreaDeletion("Reisen"));
        await archive.CreateFolderAsync("", "Reisen"); File.WriteAllText(archive.Resolve("Reisen/Notiz.txt"), "Zweite Fassung");
        var second = await archive.RecycleAreaAsync(archive.InspectAreaDeletion("Reisen"));
        await foreign.CreateFolderAsync("", "Fremde Ablage");
        var other = await foreign.RecycleAreaAsync(foreign.InspectAreaDeletion("Fremde Ablage"));
        bool restoredFirst = false, restoredSecond = false;
        try
        {
            var entries = await WindowsRecycleBin.ListAreasAsync(archive.Root);
            Pruefe(entries.Count == 2 && entries.All(item => item.Name == "Reisen"));
            foreach (var entry in entries)
            {
                string content = File.ReadAllText(Path.Combine(entry.Receipt.RecycledPath, "Notiz.txt"));
                bool isFirst = content == "Erste Fassung";
                var target = isFirst ? "Erste Reise" : "Zweite Reise";
                await archive.RestoreAreaAsync(entry, target);
                if (isFirst) restoredFirst = true; else restoredSecond = true;
                Pruefe(File.ReadAllText(archive.Resolve(target + "/Notiz.txt")) == content);
            }
            Pruefe((await WindowsRecycleBin.ListAreasAsync(foreign.Root)).Single().Name == "Fremde Ablage");
        }
        finally
        {
            if (!restoredFirst) await WindowsRecycleBin.RestoreAsync(first);
            if (!restoredSecond) await WindowsRecycleBin.RestoreAsync(second);
            await WindowsRecycleBin.RestoreAsync(other);
        }
    }

    [Fact(DisplayName = "Wiederherstellung schützt vorhandene Inhalte, Pfade und veraltete Einträge")]
    public async Task WiederherstellungSchuetztVorhandeneInhaltePfadeUndVeralteteEintraege()
    {
        var archive = NewArchive("restore-conflicts");
        await archive.CreateFolderAsync("", "Reisen"); File.WriteAllText(archive.Resolve("Reisen/Alt.txt"), "Original");
        var receipt = await archive.RecycleAreaAsync(archive.InspectAreaDeletion("Reisen"));
        bool restored = false;
        try
        {
            var entry = (await WindowsRecycleBin.ListAreasAsync(archive.Root)).Single();
            await archive.CreateFolderAsync("", "Reisen"); File.WriteAllText(archive.Resolve("Reisen/Neu.txt"), "Unberührt");
            await Abgelehnt<IOException>(() => { return archive.RestoreAreaAsync(entry, "Reisen"); });
            foreach (var name in new[] { "Eingang", "Archiv", "AblageLotse", "../Fremd", "Radio/Unterordner" })
                await Abgelehnt<InvalidDataException>(() => { return archive.RestoreAreaAsync(entry, name); });
            using var cancel = new CancellationTokenSource(); cancel.Cancel();
            await Abgelehnt<OperationCanceledException>(() => { return archive.RestoreAreaAsync(entry, "Abgebrochen", cancel.Token); });
            var forged = entry with { Receipt = entry.Receipt with { RecycledPath = archive.Resolve("Radio") } };
            await Abgelehnt<IOException>(() => { return archive.RestoreAreaAsync(forged, "Falsches Ziel"); });
            Pruefe(File.ReadAllText(archive.Resolve("Reisen/Neu.txt")) == "Unberührt" && !File.Exists(archive.Resolve("Reisen/Alt.txt")));
            await archive.RestoreAreaAsync(entry, "Gerettete Reise"); restored = true;
            Pruefe(File.ReadAllText(archive.Resolve("Gerettete Reise/Alt.txt")) == "Original");
            await Abgelehnt<IOException>(() => { return archive.RestoreAreaAsync(entry, "Noch einmal"); });
        }
        finally { if (!restored) await WindowsRecycleBin.RestoreAsync(receipt with { OriginalPath = archive.Resolve("Gerettete Reise") }); }
    }

    [Fact(DisplayName = "Papierkorb erhält Dateibytes, Umlaute, leere Ordner und erlaubt Wiederherstellung")]
    public async Task PapierkorbErhaeltDateibytesUmlauteLeereOrdnerUndErlaubtWiederherstellung()
    {
        var archive = NewArchive("recycle-roundtrip");
        await archive.CreateFolderAsync("", "Eigene Grüße");
        await archive.CreateFolderAsync("Eigene Grüße", "Leer");
        var bytes = new byte[] { 0, 7, 255, 128, 12 };
        File.WriteAllBytes(archive.Resolve("Eigene Grüße/März.bin"), bytes);
        var plan = archive.InspectAreaDeletion("Eigene Grüße");
        Pruefe(plan.FileCount == 1 && plan.FolderCount == 1);
        var receipt = await archive.RecycleAreaAsync(plan);
        try
        {
            Pruefe(!Directory.Exists(archive.Resolve(plan.Area)) && !archive.Areas.Contains(plan.Area));
            Pruefe(!string.IsNullOrEmpty(receipt.RecycledPath));
        }
        finally { await WindowsRecycleBin.RestoreAsync(receipt); }
        Pruefe(File.ReadAllBytes(archive.Resolve("Eigene Grüße/März.bin")).SequenceEqual(bytes));
        Pruefe(Directory.Exists(archive.Resolve("Eigene Grüße/Leer")) && archive.Areas.Contains(plan.Area));
    }

    [Fact(DisplayName = "Geänderte und abgebrochene Papierkorb-Aufträge lassen die Ablage bestehen")]
    public async Task GeaenderteUndAbgebrochenePapierkorbAuftraegeLassenDieAblageBestehen()
    {
        var archive = NewArchive("recycle-changes");
        var plan = archive.InspectAreaDeletion("Knuddels");
        File.WriteAllText(archive.Resolve("Knuddels/Neu.txt"), "Nach der Bestätigung erstellt");
        await Abgelehnt<IOException>(() => { return archive.RecycleAreaAsync(plan); });
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        await Abgelehnt<OperationCanceledException>(() => { return archive.RecycleAreaAsync(archive.InspectAreaDeletion("Knuddels"), cancel.Token); });
        Pruefe(File.ReadAllText(archive.Resolve("Knuddels/Neu.txt")) == "Nach der Bestätigung erstellt");
    }

    [Fact(DisplayName = "Gesperrte Ablage wird nicht dauerhaft gelöscht")]
    public async Task GesperrteAblageWirdNichtDauerhaftGeloescht()
    {
        var archive = NewArchive("recycle-lock");
        File.WriteAllText(archive.Resolve("Knuddels/Gesperrt.txt"), "Erhalten");
        using var locked = new FileStream(archive.Resolve("Knuddels/Gesperrt.txt"), FileMode.Open, FileAccess.Read, FileShare.Read);
        try { await archive.RecycleAreaAsync(archive.InspectAreaDeletion("Knuddels")); throw new Exception("Gesperrte Datei wurde verschoben."); }
        catch (Exception ex) when (ex is IOException or System.Runtime.InteropServices.COMException) { }
        Pruefe(File.Exists(archive.Resolve("Knuddels/Gesperrt.txt")));
    }

    [Fact(DisplayName = "Einzelne Dateien und Ordner wandern wiederherstellbar in den Papierkorb")]
    public async Task EinzelneDateienUndOrdnerWandernWiederherstellbarInDenPapierkorb()
    {
        var archive = NewArchive("entry-recycle"); Directory.CreateDirectory(archive.Resolve("Radio/Grüße Ordner"));
        File.WriteAllBytes(archive.Resolve("Radio/Grüße Ordner/Innen.bin"), [1, 2]); File.WriteAllBytes(archive.Resolve("Radio/Datei ß.bin"), [3, 4]);
        var result = await archive.RecycleEntriesAsync(["Radio/Grüße Ordner", "Radio/Grüße Ordner/Innen.bin", "Radio/Datei ß.bin"]);
        try { Pruefe(result.Failure == null && result.Receipts.Count == 2 && archive.Scan().Count == 0); }
        finally { await archive.RestoreEntriesAsync(result.Receipts); }
        Pruefe(File.ReadAllBytes(archive.Resolve("Radio/Grüße Ordner/Innen.bin")).SequenceEqual(new byte[] { 1, 2 }) && File.ReadAllBytes(archive.Resolve("Radio/Datei ß.bin")).SequenceEqual(new byte[] { 3, 4 }));
        foreach (var forbidden in new[] { "Radio", "Eingang", "", "AblageLotse/x.txt" }) await Abgelehnt<InvalidDataException>(() => archive.RecycleEntriesAsync([forbidden]));
        await Abgelehnt<InvalidDataException>(() => archive.RecycleEntriesAsync(["Radio/../project"]));
        await Abgelehnt<FileNotFoundException>(() => archive.RecycleEntriesAsync(["Radio/Datei ß.bin", "Radio/fehlt.txt"]));
        Pruefe(File.Exists(archive.Resolve("Radio/Datei ß.bin")), "Vorprüfung hat bereits gelöscht");
    }
}
