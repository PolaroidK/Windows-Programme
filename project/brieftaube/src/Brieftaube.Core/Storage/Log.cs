using System.Globalization;
using System.Text.RegularExpressions;

namespace Brieftaube.Core.Storage;

public interface ILog
{
    void Info(string message);
    void Warn(string message);
    void Error(string message, Exception? exception = null);
}

public sealed class NullLog : ILog
{
    public static readonly NullLog Instance = new();
    public void Info(string message) { }
    public void Warn(string message) { }
    public void Error(string message, Exception? exception = null) { }
}

/// <summary>
/// Protokoll im Programmdatenordner mit Wechsel auf protokoll.1.log ab 1 MB. Zugangsdaten werden vor dem
/// Schreiben unkenntlich gemacht, auch wenn sie versehentlich in einer Meldung landen.
/// </summary>
public sealed partial class FileLog(string path, long maxBytes = 1024 * 1024) : ILog
{
    private readonly Lock _gate = new();

    public void Info(string message) => Write("INFO", message);
    public void Warn(string message) => Write("WARNUNG", message);
    public void Error(string message, Exception? exception = null) =>
        Write("FEHLER", exception is null ? message : $"{message} ({exception.GetType().Name}: {exception.Message})");

    public static string Redact(string text) => SecretPattern().Replace(text, "***");

    private void Write(string level, string message)
    {
        var line = $"{DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)} {level} {Redact(message).ReplaceLineEndings(" ")}{Environment.NewLine}";
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var info = new FileInfo(path);
                if (info.Exists && info.Length > maxBytes) File.Move(path, Path.ChangeExtension(path, ".1.log"), overwrite: true);
                File.AppendAllText(path, line);
            }
            catch (IOException)
            {
                // Ein nicht schreibbares Protokoll darf den Abgleich nicht verhindern.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    // GitHub-Token (ghp_, gho_, ghu_, ghs_, ghr_, github_pat_) sowie Bearer-Angaben.
    [GeneratedRegex(@"(?:gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|(?i:bearer)\s+[A-Za-z0-9._\-]{8,})")]
    private static partial Regex SecretPattern();
}
