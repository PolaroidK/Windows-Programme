using AblageLotse.Core;
using Xunit;
using static AblageLotse.Tests.Testhilfen;

namespace AblageLotse.Tests;

/// <summary>Abgleichen mit GitHub über Git für Windows.</summary>
[Trait(Kategorie.Name, Kategorie.Funktion + "git")]
public sealed class GitTests
{
    [Theory(DisplayName = "Lokaler und entfernter Sicherungsstatus bleiben unterscheidbar")]
    [InlineData(18, 0, 2, true, "18 Änderungen noch sichern", "Neue Änderungen vorhanden")]
    [InlineData(0, 1, 0, true, "Sicherung noch hochladen", "Keine neuen Änderungen bekannt")]
    [InlineData(1, 0, 0, false, "1 Änderung noch sichern", "Noch nicht verbunden")]
    [InlineData(0, 0, 0, true, "Keine ungesicherten Änderungen", "Keine neuen Änderungen bekannt")]
    public void StatusBleibtUnterscheidbar(int local, int ahead, int behind, bool upstream, string localText, string remoteText)
    {
        var state = new GitState("main", local, ahead, behind, "", upstream);
        Assert.Equal(localText, GitStatusText.Local(state));
        Assert.Equal(remoteText, GitStatusText.Remote(state));
    }

    [Fact(DisplayName = "Anzahl ausstehender Änderungen wird richtig benannt")]
    public void AnzahlWirdBenannt()
    {
        Assert.Equal("1 Änderung noch sichern", GitStatusText.PendingChanges(1));
        Assert.Equal("2 Änderungen noch sichern", GitStatusText.PendingChanges(2));
    }

    [Fact(DisplayName = "Git-Abgleich, getrennte Änderungen und Konfliktschutz")]
    public async Task GitAbgleichGetrennteAenderungenUndKonfliktschutz()
    {
        var root = NewDirectory("git-local"); var service = new GitService(root);
        await Git(service, "init", "-b", "main"); await Git(service, "config", "user.name", "AblageLotse Test"); await Git(service, "config", "user.email", "test@example.invalid");
        foreach (var area in ArchiveAreas.All) { Directory.CreateDirectory(Path.Combine(root, area)); File.WriteAllText(Path.Combine(root, area, "README.md"), "# Test"); }
        Directory.CreateDirectory(Path.Combine(root, "AblageLotse")); File.WriteAllText(Path.Combine(root, "AblageLotse", "Program.txt"), "Programm eins"); File.WriteAllText(Path.Combine(root, "README.md"), "Test");
        await Git(service, "add", "."); await Git(service, "commit", "-m", "Synthetischer Ausgangsstand");
        var remote = NewDirectory("git-remote"); await Git(service, "init", "--bare", remote); await Git(service, "remote", "add", "origin", remote); await Git(service, "push", "-u", "origin", "main");
        var archive = new ArchiveRepository(root);
        await archive.CreateFolderAsync("Knuddels", "Leere Grüße");
        Pruefe((await service.StatusAsync()).LocalChanges == 1);
        await service.SyncAsync(_ => Task.FromResult(false));
        File.WriteAllText(archive.Resolve("Knuddels/Vorgemerkt.md"), "Vorgemerkter Archivinhalt");
        await Git(service, "add", "Knuddels/Vorgemerkt.md");
        await service.SyncAsync(_ => Task.FromResult(false));
        Pruefe(await Git(service, "show", "HEAD:Knuddels/Vorgemerkt.md") == "Vorgemerkter Archivinhalt");
        Pruefe(await Git(service, "rev-parse", "HEAD") == (await Git(service, "ls-remote", "origin", "refs/heads/main")).Split('\t')[0]);
        var customTopic = await archive.CreateFolderAsync("", "Steuern Grüße");
        File.WriteAllText(archive.Resolve(customTopic + "/Beleg.md"), "Synthetischer Beleg");
        await service.SyncAsync(_ => Task.FromResult(false));
        Pruefe(await Git(service, "show", "HEAD:Steuern Grüße/Beleg.md") == "Synthetischer Beleg");
        await Git(service, "rm", "-r", "--", customTopic);
        Pruefe((await service.StatusAsync()).LocalChanges == 2);
        await service.SyncAsync(_ => Task.FromResult(false));
        Pruefe(string.IsNullOrWhiteSpace(await Git(service, "status", "--porcelain")));
        var clone = NewDirectory("folder-clone"); await Git(service, "clone", "--branch", "main", remote, clone);
        var clonedArchive = new ArchiveRepository(clone);
        Pruefe(clonedArchive.ScanDirectories().Contains("Knuddels/Leere Grüße"));
        Pruefe(!clonedArchive.Scan().Any(f => f.Name == ".ablagelotse-folder"));
        Pruefe((File.GetAttributes(clonedArchive.Resolve("Knuddels/Leere Grüße/.ablagelotse-folder")) & FileAttributes.Hidden) != 0);
        File.WriteAllText(Path.Combine(root, "Radio", "Neu.md"), "Wissen"); File.WriteAllText(Path.Combine(root, "AblageLotse", "Program.txt"), "Programm zwei");
        Pruefe((await service.StatusAsync()).LocalChanges == 1);
        await service.SyncAsync(_ => Task.FromResult(false));
        Pruefe((await Git(service, "status", "--porcelain")).Contains("AblageLotse/Program.txt"));
        Pruefe(!(await Git(service, "show", "HEAD:AblageLotse/Program.txt")).Contains("zwei"));
        Pruefe((await Git(service, "show", "HEAD:Radio/Neu.md")) == "Wissen");
        File.WriteAllText(Path.Combine(root, "Radio", "Neu.md"), "Geändertes Wissen");
        Pruefe((await service.StatusAsync()).LocalChanges == 1, "Status muss auch führende Leerzeichen bei Änderungen verarbeiten.");
        File.WriteAllText(Path.Combine(root, "README.md"), "Programmdokumentation geändert");
        await Abgelehnt<InvalidOperationException>(() => service.SyncAsync(_ => Task.FromResult(false)));
        File.WriteAllText(Path.Combine(root, "README.md"), "Test");
        File.WriteAllText(Path.Combine(root, "Radio", "Weiter.md"), "Weiter");
        await Git(service, "add", "AblageLotse/Program.txt");
        await Abgelehnt<InvalidOperationException>(() => service.SyncAsync(_ => Task.FromResult(false)));
        Pruefe((await Git(service, "diff", "--cached", "--name-only")).Contains("AblageLotse/Program.txt"));
        await Git(service, "commit", "-m", "Synthetische Programmentwicklung");
        await Abgelehnt<InvalidOperationException>(() => service.SyncAsync(_ => Task.FromResult(false)));
        await Git(service, "push"); // Nur die ausdrücklich isolierte Test-Gegenstelle.
        var beforeLarge = await Git(service, "rev-parse", "HEAD");
        var large = Path.Combine(root, "Radio", "Zu-gross.bin");
        using (var stream = File.Create(large)) stream.SetLength(100L * 1024 * 1024 + 1);
        await Abgelehnt<InvalidOperationException>(() => service.SyncAsync(_ => Task.FromResult(false)));
        Pruefe(await Git(service, "rev-parse", "HEAD") == beforeLarge, "Große Datei darf keinen nicht übertragbaren Commit erzeugen.");
        Pruefe(string.IsNullOrWhiteSpace(await Git(service, "diff", "--cached", "--name-only")));
        File.Delete(large);
        File.Delete(Path.Combine(root, "Radio", "Weiter.md"));
        Directory.Delete(Path.Combine(root, "Archiv"), true);
        await service.SyncAsync(_ => Task.FromResult(false));
        Pruefe(string.IsNullOrEmpty(await Git(service, "status", "--porcelain")));
        Pruefe(await service.SyncAsync(_ => Task.FromResult(false)) == "Alles ist auf dem gleichen Stand.");
    }

    [Fact(DisplayName = "Abgleichen lädt reine GitHub-Änderungen ohne Rückfrage")]
    public async Task AbgleichenLaedtReineGitHubAenderungenOhneRueckfrage()
    {
        var (mine, mineRoot, other, otherRoot) = await GitPair("sync-load");
        File.WriteAllText(Path.Combine(otherRoot, "Radio", "Neu.md"), "Von anderswo"); await other.SyncAsync(Unexpected);
        Pruefe((await mine.SyncAsync(Unexpected)).Contains("geladen") && File.ReadAllText(Path.Combine(mineRoot, "Radio", "Neu.md")) == "Von anderswo");
    }

    [Fact(DisplayName = "Abgleichen führt beidseitige Änderungen ohne Konflikt zusammen")]
    public async Task AbgleichenFuehrtBeidseitigeAenderungenOhneKonfliktZusammen()
    {
        var (mine, mineRoot, other, otherRoot) = await GitPair("sync-merge");
        File.WriteAllText(Path.Combine(otherRoot, "Radio", "Andere.md"), "Anders"); await other.SyncAsync(Unexpected);
        await Git(other, "rm", "-q", "project/Programm.txt"); await Git(other, "commit", "-m", "Programm entfernt"); await Git(other, "push");
        File.WriteAllText(Path.Combine(mineRoot, "Radio", "Gemeinsam.md"), "Meins");
        Pruefe((await mine.SyncAsync(Unexpected)).Contains("gesichert und"));
        await SameState(mine, other);
        Pruefe(File.ReadAllText(Path.Combine(otherRoot, "Radio", "Gemeinsam.md")) == "Meins" && File.ReadAllText(Path.Combine(mineRoot, "Radio", "Andere.md")) == "Anders");
    }

    [Fact(DisplayName = "Konflikte fragen nach und behalten beide Fassungen")]
    public async Task KonflikteFragenNachUndBehaltenBeideFassungen()
    {
        var (mine, mineRoot, other, otherRoot) = await GitPair("sync-conflict"); var special = Path.Combine("Radio", "Grüße [1].md");
        File.WriteAllText(Path.Combine(otherRoot, special), "GitHub-Fassung"); File.Delete(Path.Combine(otherRoot, "Radio", "Andere.md")); File.WriteAllText(Path.Combine(otherRoot, "Radio", "Gemeinsam.md"), "Bleibt"); await other.SyncAsync(Unexpected);
        File.WriteAllText(Path.Combine(mineRoot, special), "Meine Fassung"); File.WriteAllText(Path.Combine(mineRoot, "Radio", "Andere.md"), "Geändert statt gelöscht"); File.Delete(Path.Combine(mineRoot, "Radio", "Gemeinsam.md"));
        string[] asked = []; var remoteBefore = await Git(other, "rev-parse", "HEAD");
        Pruefe((await mine.SyncAsync(p => { asked = p.ToArray(); return Task.FromResult(false); })).StartsWith("Nicht abgeglichen"));
        Pruefe(asked.Order().SequenceEqual(new[] { "Radio/Andere.md", "Radio/Gemeinsam.md", "Radio/Grüße [1].md" }.Order()), string.Join(", ", asked));
        Pruefe(File.ReadAllText(Path.Combine(mineRoot, special)) == "Meine Fassung" && (await Git(mine, "ls-remote", "origin", "refs/heads/main")).StartsWith(remoteBefore), "Ablehnung hat etwas verändert");
        await mine.SyncAsync(_ => Task.FromResult(true)); await SameState(mine, other);
        Pruefe(File.ReadAllText(Path.Combine(otherRoot, special)) == "GitHub-Fassung" && File.ReadAllText(Path.Combine(otherRoot, "Radio", "Gemeinsam.md")) == "Bleibt" && !File.Exists(Path.Combine(otherRoot, "Radio", "Andere.md")));
        var kept = Directory.GetFiles(Path.Combine(otherRoot, "Radio"), "*meine Fassung*").Select(File.ReadAllText).Order().ToArray();
        Pruefe(kept.SequenceEqual(new[] { "Geändert statt gelöscht", "Meine Fassung" }.Order()), string.Join(" | ", kept));
    }

    [Fact(DisplayName = "Abgleichen schützt offene Programmänderungen, Zusammenführungen und fehlende Verbindungen")]
    public async Task AbgleichenSchuetztOffeneProgrammaenderungenZusammenfuehrungenUndFehlendeVerbindungen()
    {
        var (mine, mineRoot, other, otherRoot) = await GitPair("sync-guard");
        File.WriteAllText(Path.Combine(otherRoot, "Radio", "Andere.md"), "Anders"); await other.SyncAsync(Unexpected);
        File.WriteAllText(Path.Combine(mineRoot, "Radio", "Gemeinsam.md"), "Meins"); File.WriteAllText(Path.Combine(mineRoot, "project", "Programm.txt"), "Offen");
        await Abgelehnt<InvalidOperationException>(() => mine.SyncAsync(Unexpected));
        Pruefe(File.ReadAllText(Path.Combine(mineRoot, "project", "Programm.txt")) == "Offen" && await Git(mine, "show", "HEAD:Radio/Gemeinsam.md") == "Meins");
        File.WriteAllText(Path.Combine(mineRoot, "project", "Programm.txt"), "Programm"); await mine.SyncAsync(Unexpected); await SameState(mine, other);
        File.WriteAllText(Path.Combine(mineRoot, "README.md"), "[A](Radio/Gemeinsam.md)\nTest"); await Abgelehnt<InvalidOperationException>(() => mine.SyncAsync(Unexpected)); File.WriteAllText(Path.Combine(mineRoot, "README.md"), "Test");
        await Git(mine, "remote", "set-url", "origin", Path.Combine(mineRoot, "fehlt")); await Abgelehnt<InvalidOperationException>(() => mine.SyncAsync(Unexpected));
        await Git(mine, "branch", "--unset-upstream"); await Abgelehnt<InvalidOperationException>(() => mine.SyncAsync(Unexpected));
    }

    [Fact(DisplayName = "Vorgemerkte Verwaltungsänderungen lassen sich nach Rückfrage mitsichern")]
    public async Task VorgemerkteVerwaltungsaenderungenLassenSichMitsichern()
    {
        var (mine, mineRoot, other, otherRoot) = await GitPair("sync-admin");
        File.WriteAllText(Path.Combine(mineRoot, ".gitattributes"), "* text=auto"); File.WriteAllText(Path.Combine(mineRoot, "agent-rules.json"), "{}");
        File.WriteAllText(Path.Combine(mineRoot, "README.md"), "Neue Startseite");
        await Git(mine, "add", ".gitattributes", "agent-rules.json", "README.md");
        // Nicht vorgemerkte Änderungen derselben Datei bleiben offen.
        File.WriteAllText(Path.Combine(mineRoot, ".gitattributes"), "* text=auto\n*.md eol=lf");
        File.WriteAllText(Path.Combine(mineRoot, "Radio", "Gemeinsam.md"), "Meins");
        var head = await Git(mine, "rev-parse", "HEAD");

        // Ohne Rückfrage und bei Ablehnung: keine Sackgasse, aber auch keine Änderung.
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => mine.SyncAsync(Unexpected));
        Pruefe(refused.Message.Contains(".gitattributes") && refused.Message.Contains("agent-rules.json") && refused.Message.Contains("README.md"), refused.Message);
        IReadOnlyList<string>? asked = null;
        await Abgelehnt<InvalidOperationException>(() => mine.SyncAsync(Unexpected, includeAdministrative: paths => { asked = paths; return Task.FromResult(false); }));
        Pruefe(asked!.SequenceEqual([".gitattributes", "README.md", "agent-rules.json"]), string.Join(", ", asked!));
        Pruefe(await Git(mine, "rev-parse", "HEAD") == head && (await Git(mine, "diff", "--cached", "--name-only")).Contains("agent-rules.json"), "Ablehnung hat den Stand verändert");

        await mine.SyncAsync(Unexpected, includeAdministrative: _ => Task.FromResult(true));
        Pruefe(await Git(mine, "show", "HEAD:.gitattributes") == "* text=auto" && File.ReadAllText(Path.Combine(mineRoot, ".gitattributes")).Contains("eol=lf"), "Nur der vorgemerkte Stand gehört in die Sicherung");
        await other.SyncAsync(Unexpected);
        Pruefe(File.ReadAllText(Path.Combine(otherRoot, "agent-rules.json")) == "{}" && File.ReadAllText(Path.Combine(otherRoot, "README.md")) == "Neue Startseite" && File.ReadAllText(Path.Combine(otherRoot, "Radio", "Gemeinsam.md")) == "Meins");

        // Programmänderungen in Unterordnern bleiben gesperrt; gefragt wird dann gar nicht erst.
        File.WriteAllText(Path.Combine(mineRoot, "project", "Programm.txt"), "Vorgemerkt"); File.WriteAllText(Path.Combine(mineRoot, ".editorconfig"), "root = true");
        await Git(mine, "add", "project/Programm.txt", ".editorconfig");
        await Abgelehnt<InvalidOperationException>(() => mine.SyncAsync(Unexpected, includeAdministrative: Unexpected));
    }
}
