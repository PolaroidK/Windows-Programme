using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Archivüberwachung und überwachte Ordner.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "ueberwachung")]
public sealed class UeberwachungTests
{
    [Fact(DisplayName = "Überwachung erkennt externe Änderungen")]
    public async Task UeberwachungErkenntExterneAenderungen()
    {
        var archive = NewArchive("monitor");
        var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var monitor = new ArchiveMonitor(archive.Root); monitor.Changed += (_, _) => signal.TrySetResult();
        File.WriteAllText(archive.Resolve("Radio/Extern.md"), "Text");
        await signal.Task.WaitAsync(TimeSpan.FromSeconds(8));
        Pruefe(archive.Scan().Count == 1);
    }

    [Fact(DisplayName = "Überwachte Ordner melden nur neue fertige Dateien und kopieren nichts")]
    public Task UeberwachteOrdnerMeldenNurNeueFertigeDateienUndKopierenNichts()
    {
        var archive = NewArchive("watch"); var folder = NewDirectory("watch-source"); var store = Path.Combine(NewDirectory("watch-profile"), "watched.json");
        string W(string name, string text = "x") { var p = Path.Combine(folder, name); File.WriteAllText(p, text); File.SetLastWriteTimeUtc(p, DateTime.UtcNow.AddMinutes(-5)); return p; }
        W("Vorher.txt"); Directory.CreateDirectory(Path.Combine(folder, "Unter"));
        var watched = new WatchedFolders(store, archive.Root); watched.Add(folder); Pruefe(watched.Scan().Count == 0);
        W("Grüße ß.pdf"); W("läuft.crdownload"); W("leer.txt", ""); W("~$Sperre.docx"); W("Unter/Tief.txt"); File.SetAttributes(W("versteckt.txt"), FileAttributes.Hidden);
        File.WriteAllText(Path.Combine(folder, "gerade.txt"), "wird geschrieben");
        var busy = W("offen.txt"); using (new FileStream(busy, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Pruefe(watched.Scan().Single().Name == "Grüße ß.pdf", string.Join(", ", watched.Scan().Select(f => f.Name)));
        File.Delete(Path.Combine(folder, "gerade.txt"));
        Pruefe(watched.Scan().Count == 2 && archive.Scan().Count == 0);
        File.Move(Path.Combine(folder, "läuft.crdownload"), Path.Combine(folder, "fertig.zip")); Pruefe(watched.Scan().Any(f => f.Name == "fertig.zip"));
        watched.MarkHandled(watched.Scan()); Pruefe(new WatchedFolders(store, archive.Root).Scan().Count == 0);
        W("Grüße ß.pdf", "neuer Inhalt"); Pruefe(watched.Scan().Single().Name == "Grüße ß.pdf", "Geänderte Datei fehlt");
        watched.Remove(folder); Pruefe(new WatchedFolders(store, archive.Root).Folders.Count == 0);
        foreach (var invalid in new[] { archive.Root, archive.Resolve("Radio"), Path.GetDirectoryName(archive.Root)! })
            try { watched.Add(invalid); throw new Exception("Überschneidung erlaubt"); } catch (InvalidDataException) { }
        watched.Add(folder); Directory.Delete(folder, true); Pruefe(watched.Scan().Count == 0);
        File.WriteAllText(store, "kaputt"); var damaged = new WatchedFolders(store, archive.Root);
        try { damaged.Add(NewDirectory("watch-x")); throw new Exception("Beschädigte Liste überschrieben"); } catch (IOException) { }
        Pruefe(File.ReadAllText(store) == "kaputt"); return Done();
    }
}
