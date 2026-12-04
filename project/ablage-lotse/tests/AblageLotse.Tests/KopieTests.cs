using System.Text;
using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>„Als Kopie verwenden“.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "kopie")]
public sealed class KopieTests
{
    [Fact(DisplayName = "Vorlagenkopie erhält Original und Inhalt bei beliebigen Formaten")]
    public async Task VorlagenkopieErhaeltOriginalUndInhaltBeiBeliebigenFormaten()
    {
        var archive = NewArchive("template-copy"); var target = NewDirectory("copy-destination");
        foreach (var name in new[] { "Checkliste Grüße.md", "Muster.json", "Bild.png", "Neu.unbekannt", "Ohne-Endung" })
        {
            var bytes = Encoding.UTF8.GetBytes("Synthetisches Original " + name);
            var path = archive.Resolve("Knuddels/" + name); File.WriteAllBytes(path, bytes);
            var file = archive.Scan().Single(f => f.FullPath == path); var copy = Path.Combine(target, name);
            await archive.CopyTemplateAsync(file, copy);
            Pruefe(File.ReadAllBytes(copy).SequenceEqual(bytes) && File.ReadAllBytes(path).SequenceEqual(bytes));
        }
        Pruefe(Directory.EnumerateFiles(target).Count() == 5);
    }

    [Fact(DisplayName = "Vorlagenkopie überschreibt weder Vorlage noch vorhandene Zieldatei")]
    public async Task VorlagenkopieUeberschreibtWederVorlageNochVorhandeneZieldatei()
    {
        var archive = NewArchive("copy-conflict"); var path = archive.Resolve("Knuddels/Checkliste.md"); File.WriteAllText(path, "Vorlage");
        var file = archive.Scan().Single(); var target = Path.Combine(NewDirectory("copy-existing"), "Grüße.md"); File.WriteAllText(target, "Vorhanden");
        await Abgelehnt<IOException>(() => archive.CopyTemplateAsync(file, target));
        await Abgelehnt<IOException>(() => archive.CopyTemplateAsync(file, path));
        Pruefe(File.ReadAllText(target) == "Vorhanden" && File.ReadAllText(path) == "Vorlage");
        Pruefe(!Directory.EnumerateFiles(Path.GetDirectoryName(target)!, "*.partial").Any());
    }

    [Fact(DisplayName = "Vorlagenkopie schützt Archivgrenzen und benötigt eine echte Vorlage")]
    public async Task VorlagenkopieSchuetztArchivgrenzenUndBenoetigtEineEchteVorlage()
    {
        var archive = NewArchive("copy-scope"); var path = archive.Resolve("Knuddels/Checkliste.md"); File.WriteAllText(path, "Vorlage");
        var file = archive.Scan().Single();
        await Abgelehnt<InvalidDataException>(() => archive.CopyTemplateAsync(file, Path.Combine(archive.Root, "AblageLotse", "Kopie.md")));
        await Abgelehnt<InvalidDataException>(() => archive.CopyTemplateAsync(file, Path.Combine(archive.Root, ".git", "Kopie.md")));
        await Abgelehnt<InvalidDataException>(() => archive.CopyTemplateAsync(file, archive.Resolve("Radio/Datei:Zusatz.md")));
        var target = archive.Resolve("Radio/Ausgefüllte Checkliste.md"); await archive.CopyTemplateAsync(file, target);
        Pruefe(File.ReadAllText(target) == "Vorlage");
        await archive.CopyTemplateAsync(archive.Scan().Single(f => f.Area == "Radio"), archive.Resolve("Radio/Andere.md"));
        Pruefe(File.ReadAllText(archive.Resolve("Radio/Andere.md")) == "Vorlage");
        await Abgelehnt<InvalidDataException>(() => archive.CopyTemplateAsync(file with { RelativePath = "Knuddels/../Radio/Ausgefüllte Checkliste.md" }, archive.Resolve("Radio/Andere.md")));
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Abgelehnt<OperationCanceledException>(() => archive.CopyTemplateAsync(file, archive.Resolve("Radio/Abgebrochen.md"), cancelled.Token));
        Pruefe(!File.Exists(archive.Resolve("Radio/Abgebrochen.md")));
        Pruefe(!Directory.EnumerateFiles(Path.Combine(archive.Root, "Radio"), "*.partial").Any());
    }
}
