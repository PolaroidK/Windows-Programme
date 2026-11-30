using System.Windows.Interop;

namespace AblageLotse.App;

/// <summary>Prüft eine Installation ohne sichtbares Fenster: Start, Archivverbindung, Dokumentleser und Suche.</summary>
internal static class SelfCheck
{
    public static async Task<int> RunAsync(MainWindow window, string resultPath)
    {
        try
        {
            new WindowInteropHelper(window).EnsureHandle(); window.ApplyTemplate();
            await window.InitializeAsync();
            var session = window.Session ?? throw new InvalidOperationException("Das Archiv wurde nicht verbunden.");
            await session.IndexTask;
            var readable = session.Files.Count(file => session.Search.TextFor(file).Length > 0);
            if (session.Files.Count > 0 && readable == 0) throw new InvalidOperationException("Der Dokumentleser liefert keine Inhalte.");
            File.WriteAllText(resultPath, $"OK: {session.Files.Count} Dateien, {readable} mit Inhalt.");
            return 0;
        }
        catch (Exception ex) { File.WriteAllText(resultPath, "FEHLER: " + ex); return 1; }
        finally { window.DisposeServices(); }
    }
}
