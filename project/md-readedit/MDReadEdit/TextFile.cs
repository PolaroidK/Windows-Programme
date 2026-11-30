using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MDReadEdit;

internal sealed record TextFile(string Text, Encoding Encoding, string Digest)
{
    internal static TextFile Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        using var stream = new MemoryStream(bytes);
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), true);
        var text = reader.ReadToEnd();
        return new(text, reader.CurrentEncoding, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    // Erst vollständig schreiben; ein Schreibfehler darf die bisherige Datei nicht kürzen.
    internal static string Save(string path, string text, Encoding encoding, string? expectedDigest)
    {
        path = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var writer = new StreamWriter(stream, encoding, leaveOpen: true))
                {
                    writer.Write(text);
                    writer.Flush();
                }
                stream.Flush(true);
            }
            var digest = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(temporary)));
            if (expectedDigest is not null && (!File.Exists(path) ||
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) != expectedDigest))
                throw new IOException("Die Datei wurde außerhalb von MD ReadEdit geändert. Bitte zuerst neu laden oder unter einem anderen Namen speichern.");
            if (File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path);
            return digest;
        }
        finally
        {
            // Eigene kurzlebige Transaktionsdatei des Speichervorgangs, keine Repo-Bereinigung.
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
