using System.Diagnostics;

namespace AblageLotse.Core;

public sealed record GitState(string Branch, int LocalChanges, int Ahead, int Behind, string Summary, bool HasUpstream = true);
public sealed record GitResult(int ExitCode, string Output, string Error);

public sealed partial class GitService(string root)
{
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
        var start = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true };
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

    private async Task<bool> CommitArchiveAsync(CancellationToken cancellation)
    {
        var scope = await ScopeAsync(cancellation);
        await AssertPublishableHistory(cancellation);
        var staged = await RequireAsync(["diff", "--cached", "--name-only", "--no-renames", "-z"], cancellation);
        if (staged.Split('\0', StringSplitOptions.RemoveEmptyEntries).Any(p => !ArchiveAreas.IsArchivePath(p) && p != "README.md"))
            throw new InvalidOperationException("Es sind Programm- oder Verwaltungsänderungen vorbereitet. Bitte diese zuerst in deinem Git-Programm abschließen. Deine Vorbereitung bleibt erhalten.");
        await AssertReadmeLinksOnly(cancellation);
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
        return !string.IsNullOrWhiteSpace(status);
    }

    private async Task AssertPublishableHistory(CancellationToken cancellation)
    {
        var commits = await RequireAsync(["rev-list", "@{upstream}..HEAD"], cancellation);
        foreach (var commit in commits.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            // Bei Zusammenführungen nur eigene Anpassungen prüfen; der GitHub-Anteil ist dort bereits veröffentlicht.
            var paths = await RequireAsync(["diff-tree", "--root", "--no-commit-id", "--name-only", "-z", "-r", "-c", commit], cancellation);
            if (paths.Split('\0', StringSplitOptions.RemoveEmptyEntries).Any(p => !ArchiveAreas.IsArchivePath(p) && p != "README.md"))
                throw new InvalidOperationException("Es stehen noch Programmänderungen zur Sicherung an. Bitte diese zuerst mit deinem Git-Programm sichern.");
        }
        // Auch eine Zusammenführung darf veröffentlichte Programmdateien nicht auf einen alten Stand setzen.
        var mergeBase = await RequireAsync(["merge-base", "HEAD", "@{upstream}"], cancellation);
        var net = await RequireAsync(["diff", "--name-only", "--no-renames", "-z", mergeBase, "HEAD"], cancellation);
        if (net.Split('\0', StringSplitOptions.RemoveEmptyEntries).Any(p => !ArchiveAreas.IsArchivePath(p) && p != "README.md"))
            throw new InvalidOperationException("Es stehen noch Programmänderungen zur Sicherung an. Bitte diese zuerst mit deinem Git-Programm sichern.");
    }

    private async Task AssertReadmeLinksOnly(CancellationToken cancellation)
    {
        var changed = await RequireAsync(["diff", "HEAD", "--name-only", "--", "README.md"], cancellation);
        if (string.IsNullOrWhiteSpace(changed)) return;
        var baseline = await RequireAsync(["show", "HEAD:README.md"], cancellation);
        var current = await File.ReadAllTextAsync(Path.Combine(root, "README.md"), cancellation);
        string Normalize(string text) => System.Text.RegularExpressions.Regex.Replace(text.Replace("\r\n", "\n").TrimEnd(), @"\]\(([^)]+)\)", match =>
            ArchiveAreas.IsArchivePath(Uri.UnescapeDataString(match.Groups[1].Value.Split('#')[0])) ? "](ARCHIVVERWEIS)" : match.Value);
        if (Normalize(baseline) != Normalize(current))
            throw new InvalidOperationException("Die Startseite wurde auch inhaltlich geändert. Bitte diese Änderung zuerst in deinem Git-Programm sichern.");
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
