using System.Diagnostics;
using System.Formats.Tar;
using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Geschützter Bereich Zugänge/ mit synthetischen Archiven, Testpasswort und lokaler Git-Gegenstelle.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "zugaenge")]
public sealed class ZugaengeTests
{
    private const string Testpasswort = "Testpasswort äöü ß";
    private static GpgTool Gpg => GpgTool.Find() ?? throw new InvalidOperationException(GpgTool.Missing);

    /// <summary>Beantwortet Rückfragen wie ein Nutzer und zählt die Passwortabfragen.</summary>
    private sealed class Nutzer(string passwort, CredentialChoice wahl = CredentialChoice.Cancel) : ICredentialPrompts
    {
        private char[]? sitzung;
        public int Passwortabfragen, Konflikte, Verworfen;
        public Task<char[]?> PassphraseAsync(bool newArchive)
        {
            if (sitzung == null) { Passwortabfragen++; sitzung = passwort.ToCharArray(); }
            return Task.FromResult<char[]?>(sitzung);
        }
        public void ForgetPassphrase() { Verworfen++; sitzung = null; }
        public Task<CredentialChoice> ConflictAsync(CredentialConflict conflict) { Konflikte++; return Task.FromResult(wahl); }
    }

    private static CredentialVault Tresor(string root, Nutzer nutzer, string papierkorb) =>
        new(root, Path.Combine(NewDirectory("profil"), "credentials.json"), nutzer, path =>
        {
            File.Move(path, Path.Combine(papierkorb, Guid.NewGuid().ToString("N") + "-" + Path.GetFileName(path)));
            return Task.CompletedTask;
        }, Gpg);

    private static string Zugang(string root, string name) => Path.Combine(root, ArchiveAreas.Access, name);

    [Fact(DisplayName = "Archiv aus GNU tar und pax mit Kopfeintrag wird gelesen, Einträge außerhalb von Zugänge werden abgelehnt")]
    public async Task ArchivformatUndPfadgrenzen()
    {
        // Gleicher Aufbau wie der dokumentierte Aufruf „tar -c Zugänge | gpg --symmetric“ mit Git für Windows.
        var quelle = NewDirectory("tar-quelle");
        Directory.CreateDirectory(Path.Combine(quelle, "Zugänge", "Android-Signierung"));
        File.WriteAllText(Path.Combine(quelle, "Zugänge", "Grüße ß.md"), "synthetisch");
        File.WriteAllBytes(Path.Combine(quelle, "Zugänge", "Android-Signierung", "test.bin"), [0, 1, 2, 255]);
        File.WriteAllText(Path.Combine(quelle, "Zugänge", CredentialArchive.ArchiveName), "ältere Archivdatei");
        var tar = Path.Combine(Path.GetDirectoryName(Gpg.Path)!, "tar.exe");
        var start = new ProcessStartInfo(tar) { WorkingDirectory = quelle, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in new[] { "-c", "Zugänge" }) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!; using var gnu = new MemoryStream();
        await process.StandardOutput.BaseStream.CopyToAsync(gnu); await process.WaitForExitAsync();
        var gelesen = CredentialArchive.Unpack(gnu.ToArray());
        Assert.Equal(["Android-Signierung/test.bin", "Grüße ß.md"], gelesen.Files.Keys.Order(StringComparer.Ordinal));
        Pruefe(CredentialArchive.Unpack(CredentialArchive.Pack(gelesen)).SameAs(gelesen), "Rundlauf muss Inhalt erhalten");

        // Ein pax-Archiv mit globalem Kopfeintrag (wie aus Python tarfile) ist ebenfalls zulässig.
        using (var pax = new MemoryStream())
        {
            using (var writer = new TarWriter(pax, TarEntryFormat.Pax, true))
            {
                writer.WriteEntry(new PaxGlobalExtendedAttributesTarEntry(new Dictionary<string, string> { ["comment"] = "synthetisch" }));
                writer.WriteEntry(new PaxTarEntry(TarEntryType.Directory, "Zugänge/"));
                writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, "Zugänge/x.md") { DataStream = new MemoryStream([1]) });
            }
            Assert.Equal(["x.md"], CredentialArchive.Unpack(pax.ToArray()).Files.Keys);
        }

        foreach (var name in new[] { "Zugänge/../Radio/x.md", "Radio/x.md", "/Zugänge/x.md" })
        {
            using var stream = new MemoryStream();
            using (var writer = new TarWriter(stream, TarEntryFormat.Pax, true))
                writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream([1]) });
            Assert.Throws<InvalidDataException>(() => CredentialArchive.Unpack(stream.ToArray()));
        }
    }

    [Fact(DisplayName = "Zugänge werden verschlüsselt gesichert, auf anderem Gerät entpackt und Kollisionen nicht still überschrieben")]
    public async Task VerschluesselnEntpackenUndKollision()
    {
        var (mine, mineRoot, other, otherRoot) = await GitPair("zugaenge");
        File.WriteAllText(Path.Combine(mineRoot, ".gitignore"), "/Zugänge/*\n!/Zugänge/Zugangsdaten.tar.gpg\n");
        await Git(mine, "add", ".gitignore"); await Git(mine, "commit", "-m", "Zugänge ausnehmen"); await Git(mine, "push");
        var papierkorb = NewDirectory("papierkorb");
        var ich = new Nutzer(Testpasswort, CredentialChoice.TakeGitHub); var meinTresor = Tresor(mineRoot, ich, papierkorb);
        var anderer = new Nutzer(Testpasswort); var andererTresor = Tresor(otherRoot, anderer, papierkorb);

        Directory.CreateDirectory(Path.Combine(mineRoot, ArchiveAreas.Access));
        File.WriteAllText(Zugang(mineRoot, "Konto.md"), "eins");
        Pruefe((await mine.SyncAsync(Unexpected, credentials: meinTresor)).Contains("verschlüsselt"));
        Assert.Equal(CredentialArchive.ArchivePath, await Git(mine, "-c", "core.quotePath=false", "ls-tree", "-r", "--name-only", "HEAD", "--", ArchiveAreas.Access));
        Pruefe(await Git(mine, "rev-parse", "HEAD") == (await Git(mine, "ls-remote", "origin", "refs/heads/main")).Split('\t')[0], "Archiv muss hochgeladen sein");

        await other.SyncAsync(Unexpected, credentials: andererTresor);
        Assert.Equal("eins", File.ReadAllText(Zugang(otherRoot, "Konto.md")));

        File.WriteAllText(Zugang(otherRoot, "Konto.md"), "zwei"); await other.SyncAsync(Unexpected, credentials: andererTresor);
        File.WriteAllText(Zugang(mineRoot, "Konto.md"), "drei");
        await mine.SyncAsync(Unexpected, credentials: meinTresor);
        Assert.Equal(1, ich.Konflikte);
        Assert.Equal("zwei", File.ReadAllText(Zugang(mineRoot, "Konto.md")));
        Assert.Equal("drei", File.ReadAllText(Assert.Single(Directory.GetFiles(papierkorb))));
        Assert.Equal(1, ich.Passwortabfragen); Assert.Equal(1, anderer.Passwortabfragen);
        await SameState(mine, other);

        // Vorgemerkter Klartext bricht vor jedem Commit ab.
        File.WriteAllText(Zugang(mineRoot, "Neu.md"), "geheim"); await Git(mine, "add", "-f", "Zugänge/Neu.md");
        var vorher = await Git(mine, "rev-parse", "HEAD");
        var fehler = await Assert.ThrowsAsync<InvalidOperationException>(() => mine.SyncAsync(Unexpected, credentials: meinTresor));
        Assert.Equal(GitService.PlainCredentials, fehler.Message);
        Pruefe(await Git(mine, "rev-parse", "HEAD") == vorher, "Klartext darf keinen Commit erzeugen");
        await Git(mine, "rm", "-q", "--cached", "Zugänge/Neu.md");

        // Ein falsches Passwort verändert nichts und wird verworfen.
        var falsch = new Nutzer("falsches Passwort");
        await Assert.ThrowsAsync<CredentialPasswordException>(() => other.SyncAsync(Unexpected, credentials: Tresor(otherRoot, falsch, papierkorb)));
        Assert.Equal(1, falsch.Verworfen);
        Assert.Equal("zwei", File.ReadAllText(Zugang(otherRoot, "Konto.md")));
    }
}
