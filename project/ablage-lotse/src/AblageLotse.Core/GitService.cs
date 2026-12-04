using System.Diagnostics;
using System.Text;

namespace AblageLotse.Core;

public sealed record GitState(string Branch, int LocalChanges, int Ahead, int Behind, string Summary, bool HasUpstream = true);
public sealed record GitResult(int ExitCode, string Output, string Error);

public sealed partial class GitService(string root)
{
    internal static readonly UTF8Encoding Utf8 = new(false);
    private readonly SemaphoreSlim sync = new(1, 1);
    private async Task<string[]> ScopeAsync(CancellationToken cancellation)
    {
        var tracked = await RequireAsync(["ls-files", "-z"], cancellation);
        var previousResult = await RunAsync(["ls-tree", "-r", "--name-only", "-z", "HEAD"], cancellation);
        var previous = previousResult.ExitCode == 0 ? previousResult.Output : "";
        return ArchiveAreas.ForRoot(root).Concat((tracked + "\0" + previous).Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Contains('/')).Select(p => p.Split('/')[0]).Where(ArchiveAreas.IsArea))
            .Distinct(StringComparer.OrdinalIgnoreCase).Append("README.md").ToArray();
    }

    public async Task<GitResult> RunAsync(IEnumerable<string> arguments, CancellationToken cancellation = default, string? input = null, bool interactive = false)
    {
        // Git schreibt Pfade und Meldungen in UTF-8; die Konsolen-Codepage des aufrufenden Prozesses ist dafür nicht maßgeblich.
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = Utf8, StandardErrorEncoding = Utf8, StandardInputEncoding = Utf8
        };
        foreach (var arg in arguments) start.ArgumentList.Add(arg);
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GCM_INTERACTIVE"] = interactive ? "true" : "false";
        if (interactive) { start.Environment["GIT_TERMINAL_PROMPT"] = "1"; start.Environment["GCM_GUI_PROMPT"] = "true"; }
        using var process = Process.Start(start) ?? throw new IOException("Git konnte nicht gestartet werden.");
        var stdout = process.StandardOutput.ReadToEndAsync(cancellation);
        var stderr = process.StandardError.ReadToEndAsync(cancellation);
        if (input != null) await process.StandardInput.WriteAsync(input.AsMemory(), cancellation);
        process.StandardInput.Close();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch { if (!process.HasExited) process.Kill(true); throw; }
        return new(process.ExitCode, await stdout, await stderr);
    }

    private async Task<string> RequireAsync(string[] args, CancellationToken cancellation = default, string? input = null)
    {
        var result = await RunAsync(args, cancellation, input);
        if (result.ExitCode != 0) throw new InvalidOperationException(FriendlyFailure(result));
        return result.Output.TrimEnd('\r', '\n');
    }

    private static bool IsSignInFailure(GitResult result)
    {
        var message = result.Error.ToLowerInvariant();
        return message.Contains("authentication") || message.Contains("credential") || message.Contains("could not read username");
    }

    private static string FriendlyFailure(GitResult result)
    {
        var message = result.Error.ToLowerInvariant();
        if (IsSignInFailure(result)) return "Die GitHub-Anmeldung wurde nicht abgeschlossen. Bitte erneut abgleichen. Lokale Dateien bleiben erhalten.";
        if (message.Contains("non-fast-forward") || message.Contains("rejected")) return "Auf GitHub sind gerade weitere Änderungen eingetroffen. Bitte erneut abgleichen; die lokale Sicherung bleibt erhalten.";
        if (message.Contains("resolve host") || message.Contains("connect")) return "GitHub ist derzeit nicht erreichbar. Lokale Dateien bleiben erhalten.";
        if (message.Contains("identity unknown") || message.Contains("auto-detect email")) return "Dein Git-Name oder deine E-Mail fehlt. Bitte die Identität in deinem Git-Programm einrichten.";
        if (message.Contains("index.lock")) return "Ein anderer Git-Vorgang ist aktiv. Bitte diesen abschließen und erneut abgleichen.";
        if (message.Contains("upstream") || message.Contains("unknown revision") || message.Contains("ambiguous argument")) return "Der Sicherungszweig ist nicht verbunden. Bitte den Klon in deinem Git-Programm mit seinem GitHub-Zweig verbinden.";
        return "Abgleich nicht möglich. Bitte Verbindung und Anmeldung prüfen.";
    }

    public async Task<GitState> StatusAsync(CancellationToken cancellation = default)
    {
        var branch = await RequireAsync(["branch", "--show-current"], cancellation);
        if (string.IsNullOrEmpty(branch)) branch = "Kein aktiver Branch";
        var scope = await ScopeAsync(cancellation);
        var local = await RequireAsync(["status", "--porcelain=v1", "-z", "--untracked-files=all", "--", .. scope], cancellation);
        var upstream = await RunAsync(["rev-list", "--left-right", "--count", "HEAD...@{upstream}"], cancellation);
        int ahead = 0, behind = 0;
        if (upstream.ExitCode == 0)
        {
            var parts = upstream.Output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2) { int.TryParse(parts[0], out ahead); int.TryParse(parts[1], out behind); }
        }
        // Bei Umbenennungen das zweite NUL-Feld unabhängig vom Dateinamen überspringen.
        var records = local.Split('\0', StringSplitOptions.RemoveEmptyEntries); int count = 0;
        for (int i = 0; i < records.Length; i++)
        {
            var record = records[i]; if (record.Length < 4 || record[2] != ' ') continue;
            count++; if (record[0] is 'R' or 'C' || record[1] is 'R' or 'C') i++;
        }
        return new(branch, count, ahead, behind, $"{count} lokale Änderungen · {ahead} ausstehende Commits · {behind} entfernte Commits" + (upstream.ExitCode == 0 ? "" : " · Kein Upstream eingerichtet"), upstream.ExitCode == 0);
    }

    /// <summary>
    /// Sichert die Ablage lokal. Vorgemerkte Verwaltungsänderungen im Archivstamm (etwa .gitattributes oder README.md)
    /// werden nach Rückfrage mitgesichert; Programmänderungen in Unterordnern bleiben dem Git-Programm vorbehalten.
    /// </summary>
    private async Task<(bool Saved, IReadOnlySet<string> Administrative)> CommitArchiveAsync(Func<IReadOnlyList<string>, Task<bool>>? includeAdministrative, CancellationToken cancellation)
    {
        await AssertNoPlainCredentialsAsync(cancellation);
        var administrative = await ConfirmAdministrativeAsync(includeAdministrative, cancellation);
        // Eine mitgesicherte Startseite wird nicht noch einmal mit ihrem ungesicherten Arbeitsstand übernommen.
        var scope = (await ScopeAsync(cancellation)).Where(p => !administrative.Contains(p)).ToArray();
        await AssertPublishableHistory(cancellation, administrative);
        if (administrative.Count > 0 && (await RunAsync(["diff", "--cached", "--quiet"], cancellation)).ExitCode != 0)
            // Gesichert wird genau der vorgemerkte Stand; nicht vorgemerkte Änderungen derselben Dateien bleiben offen.
            await RequireAsync(["commit", "-m", "Verwaltungsänderungen mit AblageLotse sichern"], cancellation);
        if (!administrative.Contains("README.md")) await AssertReadmeLinksOnly(cancellation);
        await AssertFileSizes(cancellation);
        var status = await RequireAsync(["status", "--porcelain=v1", "--", .. scope], cancellation);
        if (!string.IsNullOrWhiteSpace(status))
        {
            var included = new List<string>(); var toStage = new List<string>();
            foreach (var path in scope)
            {
                if (Directory.Exists(Path.Combine(root, path)) || File.Exists(Path.Combine(root, path)) ||
                    !string.IsNullOrEmpty(await RequireAsync(["ls-files", "--", path], cancellation)))
                { included.Add(path); toStage.Add(path); }
                else if (!string.IsNullOrEmpty(await RequireAsync(["ls-tree", "--name-only", "HEAD", "--", path], cancellation))) included.Add(path);
            }
            var existingScope = included.ToArray();
            if (toStage.Count > 0) await RequireAsync(["add", "-A", "--", .. toStage], cancellation);
            await RequireAsync(["commit", "--only", "-m", "Archiv mit AblageLotse aktualisieren", "--", .. existingScope], cancellation);
        }
        return (!string.IsNullOrWhiteSpace(status) || administrative.Count > 0, administrative);
    }

    /// <summary>Vorgemerkte oder noch nicht hochgeladene Änderungen außerhalb der Ablage; nur Verwaltungsdateien lassen sich nach Rückfrage mitsichern.</summary>
    private async Task<IReadOnlySet<string>> ConfirmAdministrativeAsync(Func<IReadOnlyList<string>, Task<bool>>? includeAdministrative, CancellationToken cancellation)
    {
        var staged = (await RequireAsync(["diff", "--cached", "--name-only", "--no-renames", "-z"], cancellation)).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var outside = new SortedSet<string>(staged.Concat(await UnpublishedPathsAsync(cancellation)).Where(p => !ArchiveAreas.IsArchivePath(p) && p != "README.md"), StringComparer.Ordinal);
        if (outside.Any(p => !ArchiveAreas.IsAdministrativeFile(p)))
            throw new InvalidOperationException("Es sind Programmänderungen vorbereitet. Bitte diese zuerst in deinem Git-Programm abschließen. Deine Vorbereitung bleibt erhalten.");
        // Eine vorgemerkte inhaltliche Änderung der Startseite ist ebenfalls eine Verwaltungsänderung.
        if (staged.Contains("README.md") && !await ReadmeLinksOnlyAsync(cancellation)) outside.Add("README.md");
        if (outside.Count == 0) return outside;
        if (includeAdministrative == null || !await includeAdministrative(outside.ToArray()))
            throw new InvalidOperationException("Nicht abgeglichen: Vorgemerkte Verwaltungsänderungen an " + string.Join(", ", outside) + " bleiben unverändert erhalten.");
        return outside;
    }

    private async Task AssertPublishableHistory(CancellationToken cancellation, IReadOnlySet<string>? confirmed = null)
    {
        if ((await UnpublishedPathsAsync(cancellation)).Any(p => !ArchiveAreas.IsArchivePath(p) && p != "README.md" && confirmed?.Contains(p) != true))
            throw new InvalidOperationException("Es stehen noch Programmänderungen zur Sicherung an. Bitte diese zuerst mit deinem Git-Programm sichern.");
    }

    /// <summary>Pfade der noch nicht hochgeladenen eigenen Commits, auch als Gesamtänderung gegenüber dem gemeinsamen Stand.</summary>
    private async Task<IReadOnlyList<string>> UnpublishedPathsAsync(CancellationToken cancellation)
    {
        var result = new List<string>();
        var commits = await RequireAsync(["rev-list", "@{upstream}..HEAD"], cancellation);
        foreach (var commit in commits.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            // Bei Zusammenführungen nur eigene Anpassungen prüfen; der GitHub-Anteil ist dort bereits veröffentlicht.
            result.AddRange((await RequireAsync(["diff-tree", "--root", "--no-commit-id", "--name-only", "-z", "-r", "-c", commit], cancellation)).Split('\0', StringSplitOptions.RemoveEmptyEntries));
        // Auch eine Zusammenführung darf veröffentlichte Programmdateien nicht auf einen alten Stand setzen.
        var mergeBase = await RequireAsync(["merge-base", "HEAD", "@{upstream}"], cancellation);
        result.AddRange((await RequireAsync(["diff", "--name-only", "--no-renames", "-z", mergeBase, "HEAD"], cancellation)).Split('\0', StringSplitOptions.RemoveEmptyEntries));
        return result;
    }

    private async Task AssertReadmeLinksOnly(CancellationToken cancellation)
    {
        if (!await ReadmeLinksOnlyAsync(cancellation))
            throw new InvalidOperationException("Die Startseite wurde auch inhaltlich geändert. Bitte die Änderung im Git-Programm vormerken, dann bietet AblageLotse das Mitsichern an.");
    }

    /// <summary>Die Startseite unterscheidet sich vom gesicherten Stand höchstens in Verweisen auf Ablagedateien.</summary>
    private async Task<bool> ReadmeLinksOnlyAsync(CancellationToken cancellation)
    {
        var changed = await RequireAsync(["diff", "HEAD", "--name-only", "--", "README.md"], cancellation);
        if (string.IsNullOrWhiteSpace(changed)) return true;
        var baseline = await RunAsync(["show", "HEAD:README.md"], cancellation);
        var path = Path.Combine(root, "README.md");
        if (baseline.ExitCode != 0 || !File.Exists(path)) return false;
        var current = await File.ReadAllTextAsync(path, cancellation);
        string Normalize(string text) => System.Text.RegularExpressions.Regex.Replace(text.Replace("\r\n", "\n").TrimEnd(), @"\]\(([^)]+)\)", match =>
            ArchiveAreas.IsArchivePath(Uri.UnescapeDataString(match.Groups[1].Value.Split('#')[0])) ? "](ARCHIVVERWEIS)" : match.Value);
        return Normalize(baseline.Output) == Normalize(current);
    }

    private async Task AssertFileSizes(CancellationToken cancellation)
    {
        var scope = await ScopeAsync(cancellation);
        var status = await RequireAsync(["status", "--porcelain=v1", "-z", "--untracked-files=all", "--", .. scope], cancellation);
        var fields = status.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < fields.Length; i++)
        {
            var record = fields[i];
            if (record.Length < 4) continue;
            var path = record[3..];
            if (record[0] is 'R' or 'C' || record[1] is 'R' or 'C') i++;
            var full = Path.Combine(root, path);
            if (File.Exists(full) && new FileInfo(full).Length > 100L * 1024 * 1024)
                throw new InvalidOperationException($"„{Path.GetFileName(path)}“ ist zu groß für GitHub (über 100 MB). Bitte diese Datei separat sichern. Die lokale Datei bleibt erhalten.");
        }
    }
}
