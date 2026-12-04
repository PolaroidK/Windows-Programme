using System.Security.Cryptography;
using System.Text;
using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Bytegleicher Import, Duplikate und Schutz vor Teilübernahmen.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "import")]
public sealed class ImportTests
{
    [Theory(DisplayName = "Bytegleicher Import unabhängig vom Format")]
    [InlineData(".md")]
    [InlineData(".pdf")]
    [InlineData(".zip")]
    [InlineData(".ps1")]
    [InlineData(".unbekannt")]
    [InlineData("")]
    public async Task BytegleicherImport(string extension)
    {
        var archive = NewArchive("format"); byte[] bytes = Encoding.UTF8.GetBytes("synthetischer Inhalt " + extension);
        var source = Source("Beispiel" + extension, bytes);
        var result = await archive.ImportAsync(source, new("Eingang", "", "Unbekannter Zweck"));
        Pruefe(result.Success && File.Exists(source)); Pruefe(File.ReadAllBytes(archive.Resolve(result.Destination)).SequenceEqual(bytes));
    }

    [Fact(DisplayName = "Duplikaterkennung über SHA-256")]
    public async Task DuplikaterkennungUeberSHA256()
    {
        var archive = NewArchive("duplicate"); var source = Source("Notiz.txt", [1, 2, 3, 4]);
        await archive.ImportAsync(source, new("Radio", "", "Test"));
        var second = await archive.ImportAsync(Source("Anderer-Name.bin", [1, 2, 3, 4]), new("Eingang", "", "Test"));
        Pruefe(second.Duplicate && archive.Scan().Count == 1);
    }

    [Fact(DisplayName = "Namenskonflikt überschreibt nichts")]
    public async Task NamenskonfliktUeberschreibtNichts()
    {
        var archive = NewArchive("conflict"); var a = Source("Datei.bin", [1, 2]); var b = Source("Datei.bin", [3, 4]);
        await archive.ImportAsync(a, new("Eingang", "", "Test"));
        await Abgelehnt<IOException>(() => archive.ImportAsync(b, new("Eingang", "", "Test")));
        Pruefe(File.ReadAllBytes(archive.Resolve("Eingang/Datei.bin")).SequenceEqual(new byte[] { 1, 2 }));
        Pruefe(File.Exists(a) && File.Exists(b)); Pruefe(!Directory.EnumerateFiles(archive.Root, "*.partial", SearchOption.AllDirectories).Any());
    }

    [Fact(DisplayName = "Abgebrochener Import erhält das Original")]
    public async Task AbgebrochenerImportErhaeltDasOriginal()
    {
        var archive = NewArchive("cancel"); var source = Source("Datei.bin", new byte[10000]);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Abgelehnt<OperationCanceledException>(() => archive.ImportAsync(source, new("Eingang", "", "Test"), cancellation: cancellation.Token));
        Pruefe(archive.Scan().Count == 0 && File.Exists(source));
    }

    [Fact(DisplayName = "Gesperrte Quelle führt zu keiner Teilübernahme")]
    public async Task GesperrteQuelleFuehrtZuKeinerTeiluebernahme()
    {
        var archive = NewArchive("locked"); var source = Source("Datei.bin", [1, 2, 3]);
        using var locked = new FileStream(source, FileMode.Open, FileAccess.Write, FileShare.None);
        await Abgelehnt<IOException>(() => archive.ImportAsync(source, new("Eingang", "", "Test")));
        Pruefe(archive.Scan().Count == 0);
    }

    [Fact(DisplayName = "Bestehender Archivinhalt wird nicht reimportiert")]
    public async Task BestehenderArchivinhaltWirdNichtReimportiert()
    {
        var archive = NewArchive("inside"); var path = archive.Resolve("Radio/Datei.txt"); File.WriteAllText(path, "Text");
        await Abgelehnt<InvalidOperationException>(() => archive.ImportAsync(path, new("Eingang", "", "Test")));
    }

    [Fact(DisplayName = "Vertrauliche Übernahme nur mit Bestätigung")]
    public async Task VertraulicheUebernahmeNurMitBestaetigung()
    {
        var archive = NewArchive("sensitive"); var source = Source("Beispiel.key", [9, 8, 7]);
        await Abgelehnt<InvalidOperationException>(() => archive.ImportAsync(source, new(ArchiveAreas.Access, "", "Test")));
        Pruefe((await archive.ImportAsync(source, new(ArchiveAreas.Access, "", "Test"), allowSensitive: true)).Success);
        Pruefe(ContentReader.Read(source).Format == "Geschützt");
        Pruefe(FileFormats.IsSensitive("Zugangsdaten/ftp.md"));
    }

    [Theory(DisplayName = "Vertraulich nach Hauptordner Zugänge und nach Namen")]
    [InlineData("Zugänge/Apple Dev ID.json", true)]
    [InlineData("Zugänge/GitHub-Token Orvonkey.txt", true)]
    [InlineData("Zugänge/Android-Signierung/keystore.properties", true)]
    [InlineData("zugänge/Notiz.md", true)]
    [InlineData(@"C:\Ablage\Zugänge\Wiederherstellungscodes.md", true)]
    [InlineData("Radio/Sender-API-Key.txt", true)]
    [InlineData("Radio/apikey.txt", true)]
    [InlineData("GitHub/client_secret.json", true)]
    [InlineData("Knuddels/Prompts/Knuddels-Prompts.md", false)]
    [InlineData("Knuddels/Zugänge-Übersicht/Plan.md", false)]
    public void VertraulichNachHauptordnerUndNamen(string path, bool sensitive)
    {
        Pruefe(FileFormats.IsSensitive(path) == sensitive, path);
        // Zerlegte Umlaute, wie sie manche Synchronisationswerkzeuge schreiben, ändern nichts.
        Pruefe(FileFormats.IsSensitive(path.Normalize(NormalizationForm.FormD)) == sensitive, path + " (zerlegt)");
        if (sensitive) Pruefe(!TextDocument.CanEdit(path, 10), path + " ist intern bearbeitbar");
    }

    [Fact(DisplayName = "Importierte README und INDEX bleiben sichtbare Originale ohne neue Übersichten")]
    public async Task ImportierteREADMEUndINDEXBleibenSichtbareOriginaleOhneNeueUebersichten()
    {
        var archive = NewArchive("navigation-originals");
        foreach (var name in new[] { "README.md", "INDEX.md" })
        {
            var source = Source(name, Encoding.UTF8.GetBytes("Persönliches Original " + name));
            var result = await archive.ImportAsync(source, new("Eingang", "", "Test"));
            Pruefe(result.Destination == "Eingang/" + name);
            Pruefe(File.ReadAllText(archive.Resolve(result.Destination)) == "Persönliches Original " + name);
            Pruefe(archive.Scan().Any(f => f.RelativePath == result.Destination));
            var moved = await archive.MoveAsync(archive.Scan().Single(f => f.RelativePath == result.Destination), "Radio", "Projekt");
            Pruefe(moved == "Radio/Projekt/" + name && File.ReadAllText(archive.Resolve(moved)) == "Persönliches Original " + name);
        }
        Pruefe(archive.Scan().Count == 2);
        Pruefe(Directory.EnumerateFiles(archive.Root, "*", SearchOption.AllDirectories).Count() == 2, "Import oder Verschiebung erzeugt unerwünschte Übersichten.");
    }

    [Fact(DisplayName = "Importstapel erkennt Duplikate mit einmalig gelesenem Bestand")]
    public async Task ImportstapelErkenntDuplikateMitEinmaligGelesenemBestand()
    {
        var archive = NewArchive("import-catalog"); var catalog = new ImportCatalog(archive.Scan());
        var a = Source("eins.txt", [1, 2, 3]); var b = Source("zwei.txt", [1, 2, 3]);
        Pruefe(!(await archive.ImportAsync(a, new("Radio", "", ""), catalog: catalog)).Duplicate);
        Pruefe((await archive.ImportAsync(b, new("Radio", "", ""), catalog: catalog)).Duplicate && archive.Scan().Count == 1);
    }
}
