using System.Text;
using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Unicode-Namen bei Import, Verschiebung und Regeln.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "namen")]
public sealed class NamenTests
{
    [Fact(DisplayName = "Gültige Dateinamen bleiben einschließlich Umlauten unverändert")]
    public Task GueltigeDateinamenBleibenEinschliesslichUmlautenUnveraendert()
    {
        foreach (var name in new[] { "Übersicht März.json", "äöü ÄÖÜ ß.md", "Grüße #1 (groß).txt", "café 日本語 📁.png", "Gruesse.txt", ".gitignore", "Grüße.txt".Normalize(NormalizationForm.FormD) })
            Pruefe(ArchiveAreas.SafeName(name) == name, "Gültiger Name wurde verändert: " + name);
        return Done();
    }

    [Fact(DisplayName = "Ungültige Windows-Namensbestandteile werden weiterhin bereinigt")]
    public Task UngueltigeWindowsNamensbestandteileWerdenWeiterhinBereinigt()
    {
        Pruefe(ArchiveAreas.SafeName("CON.txt") == "_CON.txt");
        Pruefe(ArchiveAreas.SafeName("CON .txt") == "_CON .txt");
        Pruefe(ArchiveAreas.SafeName("März: April?.txt") == "März April.txt");
        Pruefe(ArchiveAreas.SafeName("Grüße. ") == "Grüße");
        Pruefe(ArchiveAreas.SafeName("..") == "Datei");
        return Done();
    }

    [Fact(DisplayName = "Import und Verschiebung erhalten Umlaute, Leerzeichen und Links")]
    public async Task ImportUndVerschiebungErhaltenUmlauteLeerzeichenUndLinks()
    {
        var archive = NewArchive("unicode-import"); var name = "Änderungen März #1 (groß).md";
        byte[] bytes = Encoding.UTF8.GetBytes("Unveränderter synthetischer Inhalt");
        var source = Source(name, bytes);
        var imported = await archive.ImportAsync(source, new("Radio", "Grüße & Überblick", "Test"));
        Pruefe(imported.Destination == "Radio/Grüße & Überblick/" + name);
        Pruefe(File.Exists(source) && File.ReadAllBytes(archive.Resolve(imported.Destination)).SequenceEqual(bytes));
        File.WriteAllText(Path.Combine(archive.Root, "README.md"), "[Beispiel](" + string.Join('/', imported.Destination.Split('/').Select(Uri.EscapeDataString)) + "#abschnitt)");
        var moved = await archive.MoveAsync(archive.Scan().Single(), "Knuddels", "Für später/Größen");
        Pruefe(moved == "Knuddels/Für später/Größen/" + name);
        Pruefe(File.ReadAllBytes(archive.Resolve(moved)).SequenceEqual(bytes));
        var encoded = string.Join('/', moved.Split('/').Select(Uri.EscapeDataString));
        Pruefe(File.ReadAllText(Path.Combine(archive.Root, "README.md")) == "[Beispiel](" + encoded + "#abschnitt)");
        Pruefe(ArchiveBrowser.List(archive.Scan(), "Knuddels/Für später/Größen").Single().Name == name);
    }

    [Fact(DisplayName = "Ordnerübernahme und eigene Regeln erhalten Unicode-Namen")]
    public async Task OrdneruebernahmeUndEigeneRegelnErhaltenUnicodeNamen()
    {
        var archive = NewArchive("unicode-folders");
        var rules = new RuleEngine(); rules.Rules.Add(new() { Name = "Grüße", Match = "Grüße", Area = "Radio", Folder = "Übersichten März" });
        var rulesFile = Path.Combine(NewDirectory("unicode-rules"), "Regeln.json"); rules.Save(rulesFile);
        var loaded = new RuleEngine(); loaded.Load(rulesFile);
        Pruefe(loaded.Decide("Grüße.md").Folder == "Übersichten März");
        var result = await archive.ImportAsync(Source("Grüße.md", [1, 5, 9]), loaded.Decide("Grüße.md"), "Übernahme ÄÖÜ/Grüße.md");
        Pruefe(result.Destination == "Radio/Übersichten März/Übernahme ÄÖÜ/Grüße.md");
        Pruefe(archive.ScanDirectories().Contains("Radio/Übersichten März/Übernahme ÄÖÜ"));
    }

    [Fact(DisplayName = "Umlaut und ausgeschriebener Name bleiben unterschiedliche Originale")]
    public async Task UmlautUndAusgeschriebenerNameBleibenUnterschiedlicheOriginale()
    {
        var archive = NewArchive("unicode-distinct");
        await archive.ImportAsync(Source("Grüße.txt", [1, 2]), new("Eingang", "", "Test"));
        await archive.ImportAsync(Source("Gruesse.txt", [3, 4]), new("Eingang", "", "Test"));
        Pruefe(archive.Scan().Select(f => f.Name).OrderBy(n => n).SequenceEqual(new[] { "Gruesse.txt", "Grüße.txt" }.OrderBy(n => n)));
    }
}
