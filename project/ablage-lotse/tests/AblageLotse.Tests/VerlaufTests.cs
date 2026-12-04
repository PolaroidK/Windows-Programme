using System.Text;
using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Frühere Fassungen aus der lokalen Git-Historie.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "verlauf")]
public sealed class VerlaufTests
{
    [Fact(DisplayName = "Frühere Fassungen folgen Umbenennungen und erhalten Bytes")]
    public async Task FruehereFassungenFolgenUmbenennungenUndErhaltenBytes()
    {
        var (mine, root, _, _) = await GitPair("history"); var archive = new ArchiveRepository(root);
        File.WriteAllText(archive.Resolve("Radio/Grüße [1].md"), "Zweite Fassung mit ausreichend gemeinsamem Inhalt\nZeile\nZeile\n"); await mine.SyncAsync(Unexpected);
        await archive.RenameEntryAsync("Radio/Grüße [1].md", "Umbenannt ß.md"); await mine.SyncAsync(Unexpected);
        byte[] binary = [0, 255, 13, 10, 10, 128, 0]; File.WriteAllBytes(archive.Resolve("Radio/Bild.bin"), binary); await mine.SyncAsync(Unexpected);
        File.WriteAllBytes(archive.Resolve("Radio/Bild.bin"), [9]); await mine.SyncAsync(Unexpected);
        var history = await mine.HistoryAsync("Radio/Umbenannt ß.md");
        Pruefe(history.Count == 3 && history[0].Path == "Radio/Umbenannt ß.md" && history[2].Path == "Radio/Grüße [1].md", string.Join(" | ", history.Select(h => h.Path)));
        Pruefe(Encoding.UTF8.GetString(await mine.ReadVersionAsync(history[2])) == "Ausgang");
        var pictures = await mine.HistoryAsync("Radio/Bild.bin"); Pruefe((await mine.ReadVersionAsync(pictures[1])).SequenceEqual(binary));
        Pruefe(!await mine.HasUnsavedVersionAsync("Radio/Bild.bin"));
        var replaced = await archive.ReplaceFileAsync("Radio/Bild.bin", binary, await mine.HasUnsavedVersionAsync("Radio/Bild.bin"));
        Pruefe(replaced.Copy == null && replaced.Previous.SequenceEqual(new byte[] { 9 }) && File.ReadAllBytes(archive.Resolve("Radio/Bild.bin")).SequenceEqual(binary) && await mine.HasUnsavedVersionAsync("Radio/Bild.bin"));
        replaced = await archive.ReplaceFileAsync("Radio/Bild.bin", [7], true);
        Pruefe(File.ReadAllBytes(archive.Resolve(replaced.Copy!)).SequenceEqual(binary), "Ungesicherter Stand ging verloren");
        await Abgelehnt<DocumentConflictException>(() => archive.ReplaceFileAsync("Radio/Bild.bin", [1], false, [2]));
        Pruefe(File.ReadAllBytes(archive.Resolve("Radio/Bild.bin")).SequenceEqual(new byte[] { 7 }));
        await Abgelehnt<IOException>(() => archive.WriteCopyAsync(archive.Resolve("Radio/Bild.bin"), [1]));
        await Abgelehnt<InvalidDataException>(() => archive.WriteCopyAsync(Path.Combine(root, "project", "x.bin"), [1]));
        await Abgelehnt<InvalidDataException>(() => mine.HistoryAsync("project/Programm.txt"));
        File.WriteAllText(archive.Resolve("Radio/Ganz neu.md"), "neu"); Pruefe((await mine.HistoryAsync("Radio/Ganz neu.md")).Count == 0 && await mine.HasUnsavedVersionAsync("Radio/Ganz neu.md"));
    }
}
