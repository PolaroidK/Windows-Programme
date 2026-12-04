using AblageLotse.Core;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Begrenzter lokaler Inhaltsindex.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "suche")]
public sealed class SucheTests
{
    [Fact(DisplayName = "Inhaltssuche findet unbekannte Dateinamen und kombiniert Inhalt mit Thema")]
    public async Task InhaltssucheFindetUnbekannteDateinamenUndKombiniertInhaltMitThema()
    {
        var archive = NewArchive("search");
        File.WriteAllText(archive.Resolve("Radio/Notiz-4711.md"), "Jingles zwischen Musikstücken einstellen. Grüße aus dem Studio.");
        File.WriteAllText(archive.Resolve("Knuddels/Andere.md"), "Nicklisten-Icons und Botbilder");
        var index = new ContentSearchIndex();
        await index.UpdateAsync(archive.Scan(), (p, t) => Task.FromResult(ContentReader.Read(p, t)));
        var hits = index.Search(archive.Scan(), "Radio Jingles");
        Pruefe(hits.Single() is { Rank: 2 } && hits[0].Hint.Contains("Jingles"));
        Pruefe(index.Search(archive.Scan(), "grüße").Single().File.Name == "Notiz-4711.md");
        Pruefe(index.Search(archive.Scan(), "Nicklisten", "Radio").Count == 0);
        Pruefe(index.Search(archive.Scan(), "Nicklisten").Single().File.Area == "Knuddels");
    }

    [Fact(DisplayName = "Suchindex aktualisiert nur geänderte Dateien und entfernt verschwundene Inhalte")]
    public async Task SuchindexAktualisiertNurGeaenderteDateienUndEntferntVerschwundeneInhalte()
    {
        var archive = NewArchive("search-update"); var path = archive.Resolve("Radio/Probe.md");
        File.WriteAllText(path, "Alter Begriff"); int reads = 0;
        Task<ContentPreview> Read(string p, CancellationToken t) { reads++; return Task.FromResult(ContentReader.Read(p, t)); }
        var index = new ContentSearchIndex(); await index.UpdateAsync(archive.Scan(), Read); await index.UpdateAsync(archive.Scan(), Read);
        Pruefe(reads == 1);
        File.WriteAllText(path, "Neuer Suchbegriff mit anderer Länge"); await index.UpdateAsync(archive.Scan(), Read);
        Pruefe(reads == 2 && index.Search(archive.Scan(), "Alter").Count == 0 && index.Search(archive.Scan(), "Neuer").Count == 1);
        File.Delete(path); await index.UpdateAsync(archive.Scan(), Read); Pruefe(index.Search(archive.Scan(), "Neuer").Count == 0);
    }

    [Fact(DisplayName = "Zugangsdaten, Schlüssel und Parsermeldungen werden nicht als Inhalte indexiert")]
    public async Task ZugangsdatenSchluesselUndParsermeldungenWerdenNichtAlsInhalteIndexiert()
    {
        var archive = NewArchive("search-protected");
        Directory.CreateDirectory(archive.Resolve("Knuddels/FTP-Zugänge"));
        File.WriteAllText(archive.Resolve("Knuddels/FTP-Zugänge/ftp.md"), "SynthetischerGeheimwert");
        File.WriteAllText(archive.Resolve("Android/Test.key"), "SynthetischerSchlüssel");
        File.WriteAllText(archive.Resolve("Radio/Kaputt.pdf"), "kein PDF");
        Directory.CreateDirectory(archive.Resolve("Zugänge/Android-Signierung")); Directory.CreateDirectory(archive.Resolve("Knuddels/Prompts"));
        File.WriteAllText(archive.Resolve("Zugänge/Apple Dev ID.json"), "{\"geheim\":\"SynthetischerGeheimwert\"}");
        File.WriteAllText(archive.Resolve("Zugänge/GitHub-Token Orvonkey.txt"), "SynthetischerGeheimwert");
        File.WriteAllText(archive.Resolve("Zugänge/Android-Signierung/keystore.properties"), "storePassword=SynthetischerGeheimwert");
        File.WriteAllText(archive.Resolve("Knuddels/Prompts/Knuddels-Prompts.md"), "Offener Prompttext");
        int reads = 0; var index = new ContentSearchIndex();
        await index.UpdateAsync(archive.Scan(), (p, t) => { reads++; return Task.FromResult(ContentReader.Read(p, t)); });
        Pruefe(reads == 2 && index.Search(archive.Scan(), "SynthetischerGeheimwert").Count == 0);
        Pruefe(index.Search(archive.Scan(), "Prompttext").Single().File.Name == "Knuddels-Prompts.md");
        // Zugänge bleiben über ihren Namen auffindbar.
        Pruefe(index.Search(archive.Scan(), "Apple Dev").Single().File.RelativePath == "Zugänge/Apple Dev ID.json");
        Pruefe(index.Search(archive.Scan(), "Orvonkey").Single() is { File.Area: ArchiveAreas.Access } hit && hit.Hint.StartsWith("Zugang"), "Zugang im Treffer nicht erkennbar");
        // Keine Vorschau: Der Leser liefert für Dateien in Zugänge nur den Schutzhinweis.
        Pruefe(ContentReader.Read(archive.Resolve("Zugänge/GitHub-Token Orvonkey.txt")) is { Format: "Geschützt", Searchable: false } preview && !preview.Text.Contains("SynthetischerGeheimwert"));
        Pruefe(index.Search(archive.Scan(), "extern öffnen").Count == 0);
        Pruefe(index.Search(archive.Scan(), "FTP").Single().File.Name == "ftp.md");
    }

    [Fact(DisplayName = "Inhaltssuche liest echten PDF-Text")]
    public async Task InhaltssucheLiestEchtenPDFText()
    {
        var archive = NewArchive("search-pdf"); var builder = new PdfDocumentBuilder(); var page = builder.AddPage(200, 200);
        var font = builder.AddStandard14Font(Standard14Font.Helvetica); page.AddText("Jingle playlist settings", 12, new PdfPoint(10, 100), font);
        File.WriteAllBytes(archive.Resolve("Radio/4711.pdf"), builder.Build());
        var index = new ContentSearchIndex(); await index.UpdateAsync(archive.Scan(), (p, t) => Task.FromResult(ContentReader.Read(p, t)));
        Pruefe(index.Search(archive.Scan(), "playlist settings").Single().File.Name == "4711.pdf");
    }

    [Fact(DisplayName = "Ein unlesbares Dokument hält den Suchindex nicht auf und wird nicht ständig neu gelesen")]
    public async Task EinUnlesbaresDokumentHaeltDenSuchindexNichtAufUndWirdNichtStaendigNeuGelesen()
    {
        var archive = NewArchive("search-failure");
        File.WriteAllText(archive.Resolve("Radio/A-defekt.md"), "x"); File.WriteAllText(archive.Resolve("Radio/B-gut.md"), "Lesbarer Begriff");
        int reads = 0; var index = new ContentSearchIndex();
        Task<ContentPreview> Read(string p, CancellationToken t) { reads++; return p.Contains("defekt") ? throw new IOException("synthetisch") : Task.FromResult(ContentReader.Read(p, t)); }
        await index.UpdateAsync(archive.Scan(), Read); await index.UpdateAsync(archive.Scan(), Read);
        Pruefe(reads == 2 && index.Search(archive.Scan(), "Lesbarer").Count == 1);
    }

    [Fact(DisplayName = "Abgebrochene Indexierung behält bereits gelesene Dokumente")]
    public async Task AbgebrocheneIndexierungBehaeltBereitsGeleseneDokumente()
    {
        var archive = NewArchive("search-cancel");
        foreach (var n in new[] { "A", "B", "C" }) File.WriteAllText(archive.Resolve($"Radio/{n}.md"), "Begriff" + n);
        int reads = 0; var index = new ContentSearchIndex(); using var stop = new CancellationTokenSource();
        await Abgelehnt<OperationCanceledException>(() => index.UpdateAsync(archive.Scan(), (p, t) => { if (++reads == 2) stop.Cancel(); return Task.FromResult(ContentReader.Read(p, default)); }, stop.Token));
        await index.UpdateAsync(archive.Scan(), (p, t) => { reads++; return Task.FromResult(ContentReader.Read(p, t)); });
        Pruefe(reads == 3 && index.Search(archive.Scan(), "BegriffC").Count == 1, $"{reads} Lesevorgänge");
    }
}
