namespace AblageLotse.Core;

/// <summary>Ein gemeinsamer Abgleich: prüfen, lokal sichern, laden, zusammenführen und hochladen.</summary>
public sealed partial class GitService
{
    /// <param name="keepBoth">Wird nur bei echten Konflikten gefragt. Bei Ablehnung bleibt die lokale Sicherung ohne Upload erhalten.</param>
    /// <param name="includeAdministrative">Fragt, ob vorgemerkte Verwaltungsänderungen im Archivstamm mitgesichert werden. Ohne Rückfrage oder bei Ablehnung bleibt alles unverändert.</param>
    /// <param name="credentials">Geschützter Bereich Zugänge/: vor dem Laden auf Kollisionen prüfen, danach verschlüsseln beziehungsweise entpacken.</param>
    public async Task<string> SyncAsync(Func<IReadOnlyList<string>, Task<bool>> keepBoth, Action<string>? progress = null, CancellationToken cancellation = default,
        Func<IReadOnlyList<string>, Task<bool>>? includeAdministrative = null, CredentialVault? credentials = null)
    {
        await sync.WaitAsync(cancellation);
        try
        {
            if ((await RunAsync(["rev-parse", "-q", "--verify", "MERGE_HEAD"], cancellation)).ExitCode == 0)
                throw new InvalidOperationException("Im Git-Programm ist noch eine Zusammenführung offen. Bitte diese zuerst dort abschließen.");
            var (remote, remoteBranch) = await UpstreamAsync(cancellation);
            progress?.Invoke("GitHub wird geprüft …");
            await FetchOrSignInAsync(remote, progress, cancellation);

            CredentialPlan? plan = null;
            if (credentials != null)
            {
                progress?.Invoke("Zugänge werden geprüft …");
                plan = await credentials.PrepareAsync(this, cancellation);
            }

            progress?.Invoke("Änderungen werden lokal gesichert …");
            var (saved, administrative) = await CommitArchiveAsync(includeAdministrative, cancellation);

            var (ahead, behind) = await DivergenceAsync(cancellation);
            bool loaded = behind > 0;
            if (behind > 0)
            {
                progress?.Invoke("Änderungen von GitHub werden übernommen …");
                cancellation.ThrowIfCancellationRequested();
                // Ab hier nicht mitten in einer Arbeitsdatei abbrechen.
                if (ahead == 0) await RequireAsync(["merge", "--ff-only", "@{upstream}"]);
                else if (!await MergeAsync(keepBoth)) return "Nicht abgeglichen: Deine Änderungen sind lokal gesichert, aber noch nicht hochgeladen.";
                (ahead, _) = await DivergenceAsync(CancellationToken.None);
            }
            string? note = null;
            if (credentials != null && plan != null)
            {
                progress?.Invoke("Zugänge werden abgeglichen …");
                // Nach dem Laden nicht mehr mitten im Verschlüsseln oder Entpacken abbrechen.
                note = await credentials.FinishAsync(this, plan, CancellationToken.None);
                (ahead, _) = await DivergenceAsync(CancellationToken.None);
            }
            if (ahead > 0)
            {
                progress?.Invoke("Änderungen werden hochgeladen …");
                await AssertPublishableHistory(cancellation, administrative);
                await PushAsync(remote, remoteBranch, cancellation);
            }
            var result = (ahead > 0, loaded) switch
            {
                (true, true) => "Abgeglichen: Änderungen gesichert und von GitHub geladen.",
                (true, false) => "Abgeglichen: Änderungen auf GitHub gesichert.",
                (false, true) => "Abgeglichen: Änderungen von GitHub geladen.",
                _ => saved ? "Abgeglichen." : "Alles ist auf dem gleichen Stand."
            };
            return note == null ? result : result + " " + note;
        }
        finally { sync.Release(); }
    }

    private async Task<(string Remote, string Branch)> UpstreamAsync(CancellationToken cancellation)
    {
        const string missing = "Der Sicherungszweig ist nicht verbunden. Bitte den Klon in deinem Git-Programm mit seinem GitHub-Zweig verbinden.";
        var branch = (await RequireAsync(["branch", "--show-current"], cancellation)).Trim();
        if (branch.Length == 0) throw new InvalidOperationException(missing);
        var remote = (await RunAsync(["config", "--get", "branch." + branch + ".remote"], cancellation)).Output.Trim();
        var target = (await RunAsync(["config", "--get", "branch." + branch + ".merge"], cancellation)).Output.Trim();
        if (remote is "" or "." || !target.StartsWith("refs/heads/", StringComparison.Ordinal)) throw new InvalidOperationException(missing);
        return (remote, target);
    }

    private async Task FetchOrSignInAsync(string remote, Action<string>? progress, CancellationToken cancellation)
    {
        var result = await RunAsync(["fetch", remote], cancellation);
        if (result.ExitCode != 0 && IsSignInFailure(result))
        {
            // Der Klick auf „Abgleichen“ erlaubt die vorhandene interaktive Git-Anmeldung.
            progress?.Invoke("Bitte die GitHub-Anmeldung im geöffneten Fenster abschließen …");
            result = await RunAsync(["-c", "credential.interactive=true", "-c", "credential.guiPrompt=true", "fetch", remote], cancellation, interactive: true);
        }
        if (result.ExitCode != 0) throw new InvalidOperationException(FriendlyFailure(result));
    }

    private async Task<(int Ahead, int Behind)> DivergenceAsync(CancellationToken cancellation)
    {
        var parts = (await RequireAsync(["rev-list", "--left-right", "--count", "HEAD...@{upstream}"], cancellation)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return (int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
    }

    private async Task<bool> MergeAsync(Func<IReadOnlyList<string>, Task<bool>> keepBoth)
    {
        await AssertNoTrackedChangesAsync();
        var conflicts = await ConflictsAsync();
        if (conflicts.Count > 0)
        {
            // Zwei verschlüsselte Archive lassen sich nicht als Kopien nebeneinander zusammenführen.
            if (conflicts.Any(path => path.Replace('\\', '/').StartsWith(CredentialArchive.Folder + "/", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Die Zugänge wurden hier und auf GitHub verschieden gesichert. Bitte die lokale Sicherung in deinem Git-Programm zusammenführen. Deine Zugänge bleiben unverändert.");
            if (conflicts.Any(path => !ArchiveAreas.IsArchivePath(path)))
                throw new InvalidOperationException("Die Startseite oder Programmdateien wurden auf beiden Seiten verschieden geändert. Bitte diese in deinem Git-Programm zusammenführen. Deine Änderungen sind lokal gesichert.");
            if (!await keepBoth(conflicts)) return false;
            // Während der Rückfrage kann sich der Bestand geändert haben.
            await AssertNoTrackedChangesAsync();
            await KeepBothAsync(conflicts);
            if ((await ConflictsAsync()).Count > 0)
                throw new InvalidOperationException("Einige Änderungen lassen sich nicht automatisch zusammenführen. Bitte dein Git-Programm verwenden. Deine Fassungen bleiben als Kopien erhalten.");
        }
        var merge = await RunAsync(["merge", "--no-edit", "@{upstream}"]);
        if (merge.ExitCode != 0)
        {
            // Der Arbeitsstand war vor dem Zusammenführen nachweislich sauber.
            if ((await RunAsync(["rev-parse", "-q", "--verify", "MERGE_HEAD"])).ExitCode == 0) await RequireAsync(["merge", "--abort"]);
            throw new InvalidOperationException("Die Änderungen konnten nicht zusammengeführt werden. Bitte geöffnete Dateien schließen und erneut abgleichen. Deine Änderungen sind lokal gesichert.");
        }
        return true;
    }

    private async Task AssertNoTrackedChangesAsync()
    {
        if ((await RequireAsync(["status", "--porcelain=v1", "--untracked-files=no"])).Length > 0)
            throw new InvalidOperationException("Es gibt noch ungesicherte Änderungen außerhalb des Abgleichs. Bitte diese abschließen und erneut abgleichen. Deine Ablage ist lokal gesichert.");
    }

    /// <summary>Ermittelt Konflikte ausschließlich in der Git-Datenbank; Arbeitsdateien bleiben unberührt.</summary>
    private async Task<IReadOnlyList<string>> ConflictsAsync()
    {
        var result = await RunAsync(["merge-tree", "--write-tree", "--name-only", "--no-messages", "-z", "HEAD", "@{upstream}"]);
        if (result.ExitCode is not 0 and not 1) throw new InvalidOperationException("Die Konfliktprüfung ist fehlgeschlagen. Bitte Git für Windows aktualisieren. Deine Änderungen sind lokal gesichert.");
        return result.ExitCode == 0 ? [] : result.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Skip(1).Distinct(StringComparer.Ordinal).ToArray();
    }

    /// <summary>Der GitHub-Stand behält seinen Namen; die eigene Fassung wird als zusätzliche Datei daneben gesichert.</summary>
    private async Task KeepBothAsync(IReadOnlyList<string> paths)
    {
        var copies = new List<string>();
        foreach (var path in paths)
        {
            var full = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) continue;
            ArchiveRepository.AssertNoLinks(full);
            var directory = path.Contains('/') ? path[..(path.LastIndexOf('/') + 1)] : "";
            var stem = $"{directory}{Path.GetFileNameWithoutExtension(path)} (meine Fassung {DateTime.Now:yyyy-MM-dd HH-mm-ss})";
            var copy = stem + Path.GetExtension(path);
            for (int i = 2; File.Exists(Path.Combine(root, copy)); i++) copy = $"{stem} {i}{Path.GetExtension(path)}";
            File.Copy(full, Path.Combine(root, copy.Replace('/', Path.DirectorySeparatorChar)), false);
            copies.Add(copy);
        }
        if (copies.Count > 0) await RequireAsync(["--literal-pathspecs", "add", "--", .. copies]);
        foreach (var path in paths)
        {
            bool onGitHub = (await RequireAsync(["--literal-pathspecs", "ls-tree", "--name-only", "@{upstream}", "--", path])).Length > 0;
            if (onGitHub) await RequireAsync(["--literal-pathspecs", "checkout", "@{upstream}", "--", path]);
            else await RequireAsync(["--literal-pathspecs", "rm", "--quiet", "--ignore-unmatch", "--", path]);
        }
        if ((await RunAsync(["diff", "--cached", "--quiet"])).ExitCode != 0)
            await RequireAsync(["commit", "-m", "Eigene Fassungen beim Abgleich behalten"]);
    }

    private async Task PushAsync(string remote, string remoteBranch, CancellationToken cancellation)
    {
        await RequireAsync(["push", remote, "HEAD:" + remoteBranch], cancellation);
        var head = await RequireAsync(["rev-parse", "HEAD"], cancellation);
        var stored = await RequireAsync(["ls-remote", "--exit-code", remote, remoteBranch], cancellation);
        if (stored.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() != head)
            throw new InvalidOperationException("Der Upload konnte nicht bestätigt werden. Bitte erneut abgleichen; die lokale Sicherung bleibt erhalten.");
    }
}
