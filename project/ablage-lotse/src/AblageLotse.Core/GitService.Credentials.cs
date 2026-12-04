using System.Diagnostics;

namespace AblageLotse.Core;

/// <summary>Git-Zugriffe des geschützten Bereichs Zugänge/: nur das verschlüsselte Archiv wird versioniert.</summary>
public sealed partial class GitService
{
    public const string PlainCredentials = "Nicht abgeglichen: Klartext der Zugänge würde gesichert. Zugänge/ muss bis auf Zugangsdaten.tar.gpg in .gitignore ausgenommen sein. Es wurde nichts übertragen.";

    /// <summary>Blob-Kennung einer Datei in einem Stand oder <c>null</c>, wenn sie dort fehlt.</summary>
    internal async Task<string?> BlobAsync(string revision, string path, CancellationToken cancellation)
    {
        var result = await RunAsync(["rev-parse", "-q", "--verify", revision + ":" + path], cancellation);
        return result.ExitCode == 0 ? result.Output.Trim() : null;
    }

    /// <summary>Rohbytes eines Blobs; die Textausgabe von <see cref="RunAsync"/> würde Binärdaten verfälschen.</summary>
    internal async Task<byte[]> ReadBlobAsync(string blob, CancellationToken cancellation)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "cat-file", "blob", blob }) start.ArgumentList.Add(arg);
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        using var process = Process.Start(start) ?? throw new IOException("Git konnte nicht gestartet werden.");
        using var output = new MemoryStream();
        var stdout = process.StandardOutput.BaseStream.CopyToAsync(output, cancellation);
        var stderr = process.StandardError.ReadToEndAsync(cancellation);
        await process.WaitForExitAsync(cancellation); await stdout; await stderr;
        if (process.ExitCode != 0) throw new InvalidOperationException("Das Archiv der Zugänge ist im Git-Stand nicht lesbar.");
        return output.ToArray();
    }

    /// <summary>Bricht ab, bevor Klartext aus Zugänge/ vorgemerkt oder gesichert würde; nur Löschungen bleiben zulässig.</summary>
    internal async Task AssertNoPlainCredentialsAsync(CancellationToken cancellation)
    {
        var staged = (await RequireAsync(["diff", "--cached", "--name-only", "--no-renames", "--diff-filter=d", "-z"], cancellation)).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var pending = new List<string>();
        var records = (await RequireAsync(["status", "--porcelain=v1", "-z", "--untracked-files=all", "--", CredentialArchive.Folder], cancellation)).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < records.Length; i++)
        {
            var record = records[i]; if (record.Length < 4) continue;
            if (record[0] is 'R' or 'C' || record[1] is 'R' or 'C') i++;
            if (record[0] != 'D' && record[1] != 'D') pending.Add(record[3..]);
        }
        if (staged.Concat(pending).Any(CredentialArchive.IsPlainPath)) throw new InvalidOperationException(PlainCredentials);
    }

    /// <summary>Sichert ausschließlich das verschlüsselte Archiv als eigenen Commit.</summary>
    internal async Task CommitCredentialArchiveAsync(string message, CancellationToken cancellation)
    {
        await AssertNoPlainCredentialsAsync(cancellation);
        // -f: Auch eine zu weit gefasste Ausnahme in .gitignore darf das verschlüsselte Archiv nicht verdecken.
        await RequireAsync(["--literal-pathspecs", "add", "-f", "--", CredentialArchive.ArchivePath], cancellation);
        await AssertNoPlainCredentialsAsync(cancellation);
        if ((await RunAsync(["diff", "--cached", "--quiet", "--", CredentialArchive.ArchivePath], cancellation)).ExitCode != 0)
            await RequireAsync(["--literal-pathspecs", "commit", "--only", "-m", message, "--", CredentialArchive.ArchivePath], cancellation);
    }
}
