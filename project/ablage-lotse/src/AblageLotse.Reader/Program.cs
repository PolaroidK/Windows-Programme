using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using AblageLotse.Core;

namespace AblageLotse.Reader;

/// <summary>Liest je Eingabezeile einen JSON-kodierten Dateipfad und antwortet mit genau einer JSON-Zeile.</summary>
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        // Das Ende der Eingabe bedeutet, dass die Anwendung beendet wurde.
        while (input.ReadLine() is { } line) output.WriteLine(JsonSerializer.Serialize(Read(line)));
    }

    private static ContentPreview Read(string line)
    {
        try
        {
            var path = JsonSerializer.Deserialize<string>(line) ?? throw new InvalidDataException();
            return Path.GetExtension(path).Equals(".rtf", StringComparison.OrdinalIgnoreCase) && !FileFormats.IsSensitive(path) && new FileInfo(path).Length <= 32 * 1024 * 1024
                ? ReadRichText(path) : ContentReader.Read(path);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Parsermeldungen können Dokumentauszüge enthalten und werden deshalb nicht übernommen.
            return new("Inhalt konnte nicht gelesen werden.", "Keine Vorschau", Searchable: false);
        }
    }

    private static ContentPreview ReadRichText(string path)
    {
        using var stream = File.OpenRead(path);
        var box = new RichTextBox();
        var range = new TextRange(box.Document.ContentStart, box.Document.ContentEnd);
        range.Load(stream, DataFormats.Rtf);
        var text = range.Text;
        return new(text[..Math.Min(text.Length, ContentReader.MaxCharacters)], "RTF · Textvorschau", text.Length > ContentReader.MaxCharacters);
    }
}
