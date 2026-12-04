using System.Text;
using System.Text.Json;

namespace Brieftaube.Core.Storage;

/// <summary>Schreibt Dateien vollständig in eine temporäre Datei daneben und ersetzt erst dann das Ziel.</summary>
public static class AtomicFile
{
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static void WriteAllBytes(string path, ReadOnlySpan<byte> content)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path)) ?? throw new ArgumentException("Ungültiger Pfad.", nameof(path));
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(content);
                stream.Flush(true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public static void WriteJson<T>(string path, T value) =>
        WriteAllBytes(path, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, Json) + "\n"));
}
