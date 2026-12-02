using System.IO;
using System.Text;
using System.Windows;
using MDReadEdit;

internal static class Program
{
    private static int passed;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        Console.WriteLine("OK " + message); passed++;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length != 2) { Console.Error.WriteLine("Erwartet: isoliertes Arbeitsverzeichnis und PNG-Ausgabepfad"); return 2; }
        var root = Path.GetFullPath(args[0]); Directory.CreateDirectory(root);
        try { CheckFiles(root); }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        App.SuppressInteractiveStartup = true;
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        var result = 1;
        MainWindow? window = null;
        app.Startup += async (_, _) =>
        {
            try
            {
                window = new MainWindow(Path.Combine(root, "profile"))
                { Left = -32000, Top = -32000, Width = 1280, Height = 900, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
                window.Show();
                await window.ReaderReady.WaitAsync(TimeSpan.FromSeconds(45));
                window.CheckDocuments(root, Check);
                await window.CheckJsonLinks(root, Check);
                await window.CheckReaderLinks(root, Check);
                await window.CaptureCheckPreview(Path.GetFullPath(args[1]));
                Check(new FileInfo(args[1]).Length > 10000, "Echte Reader-/WPF-Vorschau aufgenommen");
                await window.CaptureJsonPreview(root, Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1]))!, "json-preview.png"), Check);
                Check(new FileInfo(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1]))!, "json-preview.png")).Length > 10000, "JSON-Ansicht mit synthetischen Daten aufgenommen");
                window.CaptureJsonEditorPreview(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1]))!, "json-editor-preview.png"), Check);
                Console.WriteLine($"{passed} Prüfungen bestanden."); result = 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
            finally { window?.FinishChecks(); app.Shutdown(); }
        };
        app.Run(); return result;
    }

    private static void CheckFiles(string root)
    {
        var path = Path.Combine(root, "Zeichen.md");
        foreach (var encoding in new Encoding[] { new UTF8Encoding(false, true), new UTF8Encoding(true, true), new UnicodeEncoding(false, true, true), new UnicodeEncoding(true, true, true) })
        {
            File.WriteAllText(path, "Ältere Notiz\r\n", encoding);
            var file = TextFile.Read(path);
            TextFile.Save(path, "Grüße\r\n", file.Encoding, file.Digest);
            var expected = encoding.GetPreamble().Concat(encoding.GetBytes("Grüße\r\n")).ToArray();
            Check(File.ReadAllBytes(path).SequenceEqual(expected), "Kodierung und BOM erhalten: " + encoding.WebName + "/" + encoding.GetPreamble().Length);
        }
        var before = TextFile.Read(path);
        File.WriteAllText(path, "Fremde Änderung");
        try { TextFile.Save(path, "Nicht überschreiben", before.Encoding, before.Digest); throw new Exception("Konflikt nicht erkannt"); }
        catch (IOException) { Check(File.ReadAllText(path) == "Fremde Änderung", "Externe Änderung bleibt erhalten"); }
        before = TextFile.Read(path);
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            try { TextFile.Save(path, "Nicht überschreiben", before.Encoding, before.Digest); throw new Exception("Sperre ignoriert"); }
            catch (IOException) { Check(true, "Gesperrte Datei meldet Fehler"); }
        }
        Check(File.ReadAllText(path) == "Fremde Änderung" && !Directory.GetFiles(root, ".*.tmp").Any(), "Fehler lässt Original und keine Transaktionsdatei zurück");
        foreach (var link in new[] { "file:///C:/test.exe", "file:///C:/test.cmd", "file:///C:/test.lnk", "file:///C:/test.exe:bild.png", "javascript:alert(1)", "file://server.invalid/share/a.md" })
            Check(DocumentLinks.Classify(new Uri(link), true) == LinkAction.Block, "Aktiven oder Netzwerk-Link sperren: " + link);
        Check(DocumentLinks.Classify(new Uri("file:///C:/TEST.MD"), true) == LinkAction.Document, "Markdown-Endung ohne Beachtung der Großschreibung");
        Check(DocumentLinks.Classify(new Uri("file:///C:/Daten.json"), true) == LinkAction.Document, "Bewussten lokalen JSON-Link intern öffnen");
        Check(DocumentLinks.Classify(new Uri("file:///C:/Daten.json"), false) == LinkAction.Block, "Lokalen JSON-Link ohne Nutzeraktion sperren");
        Check(DocumentLinks.Classify(new Uri("https://example.com"), false) == LinkAction.Block, "Navigation ohne Nutzeraktion sperren");
        Check(DocumentLinks.Classify(new Uri("https://example.com"), true) == LinkAction.Browser, "Bewussten Weblink zulassen");
    }
}
