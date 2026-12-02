using System.Text.Encodings.Web;
using System.Text.Json;

namespace MDReadEdit;

internal static class JsonEditorFormatter
{
    internal static bool TryFormat(string source, out string formatted, out string? error)
    {
        try
        {
            using var document = JsonDocument.Parse(source);
            formatted = JsonSerializer.Serialize(document.RootElement, new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            var newline = source.Contains("\r\n", StringComparison.Ordinal) ? "\r\n"
                : source.Contains('\r') ? "\r" : "\n";
            if (newline != "\n") formatted = formatted.Replace("\n", newline, StringComparison.Ordinal);
            error = null;
            return true;
        }
        catch (JsonException ex)
        {
            formatted = source;
            var location = ex.LineNumber is long line ? $"Zeile {line + 1}" : "unbekannte Zeile";
            error = $"JSON konnte nicht formatiert werden ({location}).";
            return false;
        }
    }
}
