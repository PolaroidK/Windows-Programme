using System.Security.Cryptography;
using System.Text;

namespace AblageLotse.Core;

/// <summary>Textdatei mit ihrer ursprünglichen Kodierung, ihren Zeilenenden und dem geladenen Stand.</summary>
public sealed class TextDocument
{
    public const int MaxBytes = 5 * 1024 * 1024;
    public string Text { get; }
    internal byte[] Hash { get; }
    private readonly Encoding encoding;
    private readonly byte[] preamble;
    private readonly string? newLine;

    private TextDocument(string text, byte[] hash, Encoding encoding, byte[] preamble)
    {
        Text = text; Hash = hash; this.encoding = encoding; this.preamble = preamble;
        int windows = Count(text, "\r\n"), all = Count(text, "\n");
        newLine = Count(text, "\r") != windows ? null : all == 0 || windows == all ? "\r\n" : windows == 0 ? "\n" : null;
    }

    public static bool CanEdit(string path, long size) => size <= MaxBytes &&
        FileFormats.Text.Contains(Path.GetExtension(path)) && !FileFormats.IsSensitive(path);

    public static TextDocument Parse(byte[] bytes)
    {
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Die Datei ist zum Bearbeiten zu groß. Bitte mit einem Windows-Programm öffnen.");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        foreach (var known in new Encoding[] { new UTF8Encoding(true, true), new UnicodeEncoding(false, true, true), new UnicodeEncoding(true, true, true) })
        {
            var mark = known.GetPreamble();
            if (!bytes.AsSpan().StartsWith(mark)) continue;
            try { return new(known.GetString(bytes, mark.Length, bytes.Length - mark.Length), SHA256.HashData(bytes), known, mark); }
            catch (DecoderFallbackException ex) { throw new InvalidDataException("Die Textkodierung ist beschädigt. Bitte mit einem Windows-Programm öffnen.", ex); }
        }
        if (bytes.Contains((byte)0)) throw new InvalidDataException("Die Datei enthält keinen bearbeitbaren Text. Bitte mit einem Windows-Programm öffnen.");
        var utf8 = new UTF8Encoding(false, true);
        try { return new(utf8.GetString(bytes), SHA256.HashData(bytes), utf8, []); }
        catch (DecoderFallbackException)
        {
            var windows = Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            try
            {
                var text = windows.GetString(bytes);
                return new(text, SHA256.HashData(bytes), windows, []);
            }
            catch (DecoderFallbackException ex) { throw new InvalidDataException("Die Textkodierung wird nicht unterstützt. Bitte mit einem Windows-Programm öffnen.", ex); }
        }
    }

    /// <summary>Behält Kodierung und einheitliche Zeilenenden. Unveränderter Text ergibt exakt dieselben Bytes.</summary>
    internal byte[] Encode(string text)
    {
        if (newLine != null) text = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", newLine);
        try { return [.. preamble, .. encoding.GetBytes(text)]; }
        catch (EncoderFallbackException) { return new UTF8Encoding(false, true).GetBytes(text); }
    }

    private static int Count(string text, string value)
    {
        int count = 0;
        for (int i = text.IndexOf(value, StringComparison.Ordinal); i >= 0; i = text.IndexOf(value, i + value.Length, StringComparison.Ordinal)) count++;
        return count;
    }
}

/// <summary>Die Datei wurde seit dem Öffnen außerhalb des Editors verändert.</summary>
public sealed class DocumentConflictException() : IOException("Die Datei wurde inzwischen an anderer Stelle geändert.");
