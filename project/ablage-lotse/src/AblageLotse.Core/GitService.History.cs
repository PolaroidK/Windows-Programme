using System.Diagnostics;
using System.Globalization;

namespace AblageLotse.Core;

/// <summary>Gespeicherte Fassung einer Datei; Path ist ihr damaliger Ort.</summary>
public sealed record FileVersion(string Commit, DateTimeOffset Date, string Subject, string Path)
{
    public string Label => Date.ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.CurrentCulture);
}

/// <summary>Liest frühere Fassungen ausschließlich aus der lokalen Git-Historie.</summary>
public sealed partial class GitService
{
    private const int MaxVersions = 200;
    private const long MaxVersionBytes = 100L * 1024 * 1024;

    public async Task<IReadOnlyList<FileVersion>> HistoryAsync(string path, CancellationToken cancellation = default)
    {
        if (!ArchiveAreas.IsArchivePath(path)) throw new InvalidDataException("Bitte eine Datei aus der Ablage auswählen.");
        // Umbenennungen und Verschiebungen werden verfolgt; je Fassung wird der damalige Pfad übernommen.
        var log = await RequireAsync(["--literal-pathspecs", "log", "--follow", "-M", "-n", MaxVersions.ToString(CultureInfo.InvariantCulture), "--format=%x1e%H%x1f%cI%x1f%s", "--name-status", "-z", "--", path], cancellation);
        var versions = new List<FileVersion>();
        foreach (var record in log.Split('\x1e', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = record.Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(f => f.Trim('\n')).Where(f => f.Length > 0).ToArray();
            var header = fields.Length > 0 ? fields[0].Split('\x1f') : [];
            if (header.Length < 3 || fields.Length < 3 || fields[1].StartsWith('D')) continue;
            versions.Add(new(header[0], DateTimeOffset.Parse(header[1], CultureInfo.InvariantCulture), header[2], fields[^1]));
        }
        return versions;
    }

    public async Task<byte[]> ReadVersionAsync(FileVersion version, CancellationToken cancellation = default)
    {
        var name = version.Commit + ":" + version.Path;
        var size = long.Parse(await RequireAsync(["cat-file", "-s", name], cancellation), CultureInfo.InvariantCulture);
        if (size > MaxVersionBytes) throw new InvalidDataException("Diese Fassung ist zum Wiederherstellen im Programm zu groß.");
        // --filters liefert dieselben Zeilenenden wie Git im Arbeitsverzeichnis.
        var start = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, StandardErrorEncoding = Utf8 };
        foreach (var argument in new[] { "cat-file", "--filters", name }) start.ArgumentList.Add(argument);
        start.Environment["GIT_TERMINAL_PROMPT"] = "0"; start.Environment["GCM_INTERACTIVE"] = "false";
        using var process = Process.Start(start) ?? throw new IOException("Git konnte nicht gestartet werden.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation); limit.CancelAfter(TimeSpan.FromMinutes(1));
        try
        {
            using var content = new MemoryStream();
            var errors = process.StandardError.ReadToEndAsync(limit.Token);
            await process.StandardOutput.BaseStream.CopyToAsync(content, limit.Token);
            await process.WaitForExitAsync(limit.Token); await errors;
            if (process.ExitCode != 0) throw new IOException("Diese Fassung konnte nicht gelesen werden.");
            return content.ToArray();
        }
        catch { if (!process.HasExited) process.Kill(true); throw; }
    }

    /// <summary>Enthält die Datei Änderungen, die noch in keiner gespeicherten Fassung stehen?</summary>
    public async Task<bool> HasUnsavedVersionAsync(string path, CancellationToken cancellation = default) =>
        (await RequireAsync(["--literal-pathspecs", "status", "--porcelain=v1", "--untracked-files=all", "--ignored", "--", path], cancellation)).Length > 0;
}
