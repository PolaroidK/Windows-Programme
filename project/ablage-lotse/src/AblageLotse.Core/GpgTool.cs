using System.Diagnostics;
using System.Text;

namespace AblageLotse.Core;

/// <summary>Das eingegebene Passwort passt nicht zum verschlüsselten Archiv.</summary>
public sealed class CredentialPasswordException() : InvalidOperationException("Das Passwort für die Zugänge stimmt nicht. Es wurde nichts verändert.");

/// <summary>
/// Symmetrische Ver- und Entschlüsselung mit GnuPG aus Git für Windows oder Gpg4win.
/// Passwort und Daten laufen ausschließlich über die Standardeingabe, nie über Befehlszeile, Umgebung oder Dateien.
/// </summary>
public sealed class GpgTool
{
    public const string Missing = "GnuPG wurde nicht gefunden. Bitte Git für Windows oder Gpg4win installieren; die Zugänge bleiben bis dahin unverändert.";
    public string Path { get; }
    private readonly string? gpgconf;

    public GpgTool(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException(Missing, path);
        Path = path;
        var conf = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path)!, "gpgconf.exe");
        gpgconf = File.Exists(conf) ? conf : null;
    }

    /// <summary>Erste vorhandene gpg.exe: Git für Windows (neben dem gefundenen git.exe oder im Standardordner), dann Gpg4win, dann PATH.</summary>
    public static GpgTool? Find() => Candidates().Where(File.Exists).Select(p => new GpgTool(p)).FirstOrDefault();

    public static IEnumerable<string> Candidates()
    {
        var path = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var git in path.Select(d => SafeCombine(d, "git.exe")).OfType<string>().Where(File.Exists))
        {
            // git.exe liegt unter <Git>\cmd, <Git>\bin oder <Git>\mingw64\bin; gpg.exe unter <Git>\usr\bin.
            for (var dir = new DirectoryInfo(System.IO.Path.GetDirectoryName(git)!).Parent; dir != null; dir = dir.Parent)
            {
                var candidate = System.IO.Path.Combine(dir.FullName, "usr", "bin", "gpg.exe");
                if (File.Exists(candidate)) { yield return candidate; break; }
            }
        }
        foreach (var root in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }.Select(Environment.GetFolderPath).Where(r => r.Length > 0))
        {
            yield return System.IO.Path.Combine(root, "Git", "usr", "bin", "gpg.exe");
            yield return System.IO.Path.Combine(root, "GnuPG", "bin", "gpg.exe");
            yield return System.IO.Path.Combine(root, "Gpg4win", "bin", "gpg.exe");
        }
        foreach (var candidate in path.Select(d => SafeCombine(d, "gpg.exe")).OfType<string>()) yield return candidate;
    }

    private static string? SafeCombine(string directory, string file)
    {
        try { return System.IO.Path.IsPathFullyQualified(directory) ? System.IO.Path.Combine(directory, file) : null; }
        catch (ArgumentException) { return null; }
    }

    public Task<byte[]> EncryptAsync(byte[] plain, ReadOnlyMemory<char> passphrase, CancellationToken cancellation = default) =>
        RunAsync(["--symmetric", "--cipher-algo", "AES256"], plain, passphrase, cancellation);

    public Task<byte[]> DecryptAsync(byte[] encrypted, ReadOnlyMemory<char> passphrase, CancellationToken cancellation = default) =>
        RunAsync(["--decrypt"], encrypted, passphrase, cancellation);

    private async Task<byte[]> RunAsync(string[] operation, byte[] data, ReadOnlyMemory<char> passphrase, CancellationToken cancellation)
    {
        if (passphrase.Span.IndexOfAny('\r', '\n') >= 0) throw new ArgumentException("Das Passwort darf keinen Zeilenumbruch enthalten.", nameof(passphrase));
        // Ein kurzer eigener Ordner: gpg-agent scheitert an langen Socketpfaden, und kein vorhandener Schlüsselbund wird berührt.
        var home = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "alg-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(home);
        var secret = new byte[Encoding.UTF8.GetMaxByteCount(passphrase.Length) + 1];
        try
        {
            int length = Encoding.UTF8.GetBytes(passphrase.Span, secret); secret[length++] = (byte)'\n';
            // Relativer Home-Ordner, damit msys- und native gpg.exe denselben Aufruf verstehen.
            var start = Start(Path, home, ["--homedir", ".", "--batch", "--no-tty", "--quiet", "--yes", "--no-options", "--no-permission-warning",
                "--pinentry-mode", "loopback", "--passphrase-fd", "0", "--no-symkey-cache", .. operation]);
            using var process = Process.Start(start) ?? throw new IOException(Missing);
            using var output = new MemoryStream();
            var stdout = process.StandardOutput.BaseStream.CopyToAsync(output, cancellation);
            var stderr = process.StandardError.ReadToEndAsync(cancellation);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            try
            {
                var input = process.StandardInput.BaseStream;
                try
                {
                    await input.WriteAsync(secret.AsMemory(0, length), timeout.Token);
                    await input.WriteAsync(data, timeout.Token);
                    input.Close();
                }
                // gpg beendet sich bei falschem Passwort, bevor alle Daten gelesen sind; maßgeblich ist dann sein Exitcode.
                catch (IOException) when (!timeout.IsCancellationRequested) { }
                await process.WaitForExitAsync(timeout.Token);
                await stdout;
            }
            catch { if (!process.HasExited) process.Kill(true); throw; }
            var error = await stderr;
            if (process.ExitCode == 0) return output.ToArray();
            if (operation[0] == "--decrypt" && (error.Contains("bad session key", StringComparison.OrdinalIgnoreCase) || error.Contains("bad passphrase", StringComparison.OrdinalIgnoreCase)))
                throw new CredentialPasswordException();
            if (operation[0] == "--decrypt" && error.Contains("no valid OpenPGP data", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Das Archiv der Zugänge ist beschädigt oder kein GnuPG-Archiv. Es wurde nichts verändert.");
            throw new IOException("GnuPG konnte die Zugänge nicht verarbeiten. Es wurde nichts verändert.");
        }
        finally
        {
            Array.Clear(secret);
            await StopAgentAsync(home);
            for (int attempt = 0; attempt < 10 && Directory.Exists(home); attempt++)
            {
                try { Directory.Delete(home, true); }
                catch (IOException) { await Task.Delay(100, CancellationToken.None); }
                catch (UnauthorizedAccessException) { await Task.Delay(100, CancellationToken.None); }
            }
        }
    }

    private static ProcessStartInfo Start(string file, string home, IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo(file)
        {
            WorkingDirectory = home, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        // Englische Meldungen für die Fehlerzuordnung; ein fremder Schlüsselbund bleibt unbeachtet.
        start.Environment["LC_ALL"] = "C"; start.Environment["LANGUAGE"] = "C"; start.Environment.Remove("GNUPGHOME");
        return start;
    }

    /// <summary>Beendet den zum eigenen Home-Ordner gestarteten gpg-agent, damit kein Prozess die Sitzung überdauert.</summary>
    private async Task StopAgentAsync(string home)
    {
        if (gpgconf == null || !File.Exists(System.IO.Path.Combine(home, "S.gpg-agent"))) return;
        try
        {
            var start = Start(gpgconf, home, ["--homedir", ".", "--kill", "gpg-agent"]);
            using var process = Process.Start(start);
            if (process == null) return;
            process.StandardInput.Close();
            _ = process.StandardOutput.ReadToEndAsync(); _ = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try { await process.WaitForExitAsync(timeout.Token); } catch (OperationCanceledException) { process.Kill(true); }
        }
        catch (System.ComponentModel.Win32Exception) { }
    }
}
