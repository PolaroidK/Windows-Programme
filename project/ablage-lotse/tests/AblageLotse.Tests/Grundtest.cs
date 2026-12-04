using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Stufe 2: Archiv öffnen, eine Datei nach gemerkter Zuordnung ablegen und den Stand nach einem Neustart wiederfinden.</summary>
[Trait(Kategorie.Name, Kategorie.Grundtest)]
public sealed class Grundtest
{
    [Fact(DisplayName = "Ablegen nach gemerkter Zuordnung bleibt nach einem Neustart erhalten")]
    public async Task AblegenBleibtNachNeustartErhalten()
    {
        var archive = NewArchive("grundtest");
        var rulesFile = Path.Combine(NewDirectory("grundtest-profil"), "rules.json");
        var rules = new RuleEngine(); rules.Remember("Sendeplan", "Radio/Pläne"); rules.Save(rulesFile);
        byte[] bytes = [1, 2, 3, 255];
        var source = Source("Sendeplan März.pdf", bytes);

        var result = await archive.ImportAsync(source, rules.Decide("Sendeplan März.pdf"));
        Pruefe(result.Success && result.Destination == "Radio/Pläne/Sendeplan März.pdf", result.Message);

        var reopened = new ArchiveRepository(archive.Root); var reloaded = new RuleEngine(); reloaded.Load(rulesFile);
        var file = reopened.Scan().Single();
        Pruefe(file.RelativePath == result.Destination && File.ReadAllBytes(file.FullPath).SequenceEqual(bytes) && File.Exists(source));
        Pruefe(reloaded.Decide("Sendeplan April.pdf").RelativeFolder == "Radio/Pläne");
    }
}
