using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace MDReadEdit;

// Derselbe Fenster-, Speicher- und Reader-Code, ausschließlich mit isolierten Beispieldaten.
public partial class MainWindow
{
    internal void CheckDocuments(string root, Action<bool, string> check)
    {
        var path = Path.Combine(root, "Notiz.md");
        File.WriteAllText(path, "# Beispiel\n\n- [x] Lesen\n- [ ] Bearbeiten\n\n| Thema | Stand |\n| --- | --- |\n| Vorschau | Bereit |\n\n> Alle Inhalte sind synthetisch.");
        OpenFile(path);
        check(!isEditorVisible && openDocuments.Count == 1, "Datei startet im Reader");
        OpenFile(path.ToUpperInvariant());
        check(openDocuments.Count == 1, "Erneutes Öffnen aktiviert denselben Tab");
        SetMode(true);
        MarkdownEditor.Text += "\n\nÄnderung mit Umlauten: ä ö ü ß";
        check(isDirty && activeDocument!.IsDirty, "Änderung markiert den Tab");
        check(SaveDocument() && !isDirty && File.ReadAllText(path).Contains("Änderung"), "Speichern über die Oberfläche");
        File.WriteAllText(path, "# Neu geladen");
        ReloadDocument();
        check(MarkdownEditor.Text == "# Neu geladen" && !isDirty, "Externe Änderung neu laden");
        foreach (var (input, expected) in new[] { ("- [x] Fertig", "- [ ] "), ("9. Punkt", "10. "), ("> Zitat", "> ") })
        {
            MarkdownEditor.Text = input;
            MarkdownEditor.CaretOffset = input.Length;
            check(ContinueMarkdownBlock() && MarkdownEditor.Text.EndsWith(Environment.NewLine + expected), "Markdown fortsetzen: " + input);
        }
        MarkdownEditor.Text = "- "; MarkdownEditor.CaretOffset = 2;
        check(ContinueMarkdownBlock() && MarkdownEditor.Text == "", "Leerer Eintrag beendet die Liste");
        MarkdownEditor.Text = "Beispiel";
        MarkdownEditor.Select(0, 8);
        markdownCommands.Apply("bold");
        check(MarkdownEditor.Text == "**Beispiel**", "Markdown-Formatierung erhält die Auswahl");
        MarkdownEditor.Text = "Alt";
        MarkdownEditor.Select(0, 3);
        markdownCommands.Apply("h2");
        check(MarkdownEditor.Text == "## Alt", "Markdown-Überschrift wird eingefügt");
        MarkdownEditor.Text = "Eins\nZwei";
        MarkdownEditor.Select(0, MarkdownEditor.Text.Length);
        markdownCommands.Apply("bullet");
        check(MarkdownEditor.Text == "- Eins\n- Zwei", "Markdown-Liste formatiert mehrere Zeilen");
        markdownCommands.Apply("bullet");
        check(MarkdownEditor.Text == "Eins\nZwei", "Markdown-Liste lässt sich zurücknehmen");
        MarkdownEditor.Text = "Link";
        MarkdownEditor.Select(0, 4);
        markdownCommands.InsertLink();
        check(MarkdownEditor.Text == "[Link](https://example.com)", "Markdown-Link erhält den ausgewählten Text");
        MarkdownEditor.Text = "<script>alert(1)</script><img src=\"x\" onerror=\"alert(1)\"><iframe src=\"https://example.com\"></iframe><p align=\"center\">Überschrift</p>";
        var html = RenderMarkdownDocument();
        check(!html.Contains("<script") && !html.Contains("onerror") && !html.Contains("<iframe") && html.Contains("align=\"center\""), "HTML bereinigen und README-Ausrichtung erhalten");
        check(!MarkdownDocumentRenderer.RewriteImageTag("<img src=\"%5c%5cserver.invalid%5cshare%5cx.png\">", root).Contains("src="), "Netzwerkbilder ohne Dateizugriff sperren");
        var jsonPath = Path.Combine(root, "Daten.json");
        File.WriteAllText(jsonPath, "{\"Beispiel\":\"<script>gefährlich</script>\",\"Fertig\":true}");
        OpenFile(jsonPath);
        check(RenderJsonDocument().Contains("&lt;script&gt;") && !RenderJsonDocument().Contains("<script>"), "JSON-Inhalt bleibt Text");
        var longName = "Langer Titel für ein Beispielobjekt mit vielen Wörtern";
        var objectHtml = JsonDocumentRenderer.Render(JsonSerializer.Serialize(new { name = longName, beschreibung = "Ein längerer, gut lesbarer Text." }), null);
        check(objectHtml.Split("</section>")[0].Split(System.Net.WebUtility.HtmlEncode(longName)).Length == 2 && !objectHtml.Contains("json-summary-detail"), "JSON-Objektüberschrift wiederholt keine langen Werte");
        check(BuildReaderHtml(objectHtml).Contains(".json-string { color: var(--ink)"), "JSON-Texte verwenden die gut lesbare Textfarbe");
        var sampleJson = "{\"abschnitt\":{\"liste\":[\"Erster Punkt\",\"Zweiter Punkt\"],\"aktiv\":true},\"wert\":null}";
        var readable = JsonDocumentRenderer.Render(sampleJson, null);
        check(readable.Contains("<details class=\"json-section\" open>") && readable.Contains("<ol class=\"json-list-items\">") && readable.Contains("Erster Punkt"), "JSON-Abschnitte und Textlisten sind aufgeklappt lesbar");
        var labels = JsonDocumentRenderer.Render("{\"binding_framework\":\"Text\",\"schemaVersion\":1}", null);
        check(labels.Contains("Verbindlicher Rahmen") && labels.Contains("Schema Version") && labels.Contains("JSON-Schlüssel: binding_framework"), "JSON-Überschriften sind lesbar und Originalschlüssel bleiben erkennbar");
        var translated = JsonDocumentRenderer.Render("{\"ueberblick\":\"Inhalt\",\"eintraege\":[1],\"pruefung\":true,\"steuer\":5}", null);
        check(translated.Contains(System.Net.WebUtility.HtmlEncode("Überblick")) && translated.Contains(System.Net.WebUtility.HtmlEncode("Einträge")) && translated.Contains(System.Net.WebUtility.HtmlEncode("Prüfung")) && translated.Contains("Steuer"), "Bekannte Bezeichnungen erhalten Umlaute; unbekannte Schlüssel bleiben erhalten");
        var standardLabels = JsonDocumentRenderer.Render("{\"principles\":[],\"verification\":{},\"changes\":[],\"scope\":\".\"}", null);
        check(standardLabels.Contains(System.Net.WebUtility.HtmlEncode("Grundsätze")) && standardLabels.Contains(System.Net.WebUtility.HtmlEncode("Prüfung")) && standardLabels.Contains(System.Net.WebUtility.HtmlEncode("Änderungen")) && standardLabels.Contains("Geltungsbereich"), "Typische Standardfelder erscheinen auf Deutsch mit Umlauten");
        check(translated.Contains("JSON-Schlüssel: ueberblick") && translated.Contains("JSON-Schlüssel: eintraege"), "Originalschlüssel bleiben beim Übersetzen erhalten");
        check(JsonDocumentRenderer.Render("{\"name\":\"Titel\",\"name\":\"Zweiter Titel\"}", null).Contains("Zweiter Titel"), "Doppelte JSON-Schlüssel gehen in der Leseansicht nicht verloren");
        check(readable.Contains("json-boolean") && readable.Contains("json-null"), "JSON-Werte behalten ihre Typen");
        check(JsonDocumentRenderer.Render("[1,2]", null).Contains("2 Einträge") && JsonDocumentRenderer.Render("42", null).Contains("42"), "JSON-Wurzeln als Liste und Einzelwert werden angezeigt");
        check(JsonDocumentRenderer.Render("{", null).Contains("JSON konnte nicht gelesen werden"), "Ungültiges JSON zeigt den Fehler und Quelltext");
        SetMode(true);
        check(JsonToolbar.Visibility == Visibility.Visible && MarkdownToolbar.Visibility == Visibility.Collapsed && MarkdownEditor.SyntaxHighlighting is not null, "JSON-Editor zeigt Syntaxfarben und passende Werkzeuge");
        check(MarkdownEditor.Text == File.ReadAllText(jsonPath), "Formatwechsel verändert den JSON-Quelltext nicht");
        var beforeFormat = MarkdownEditor.Text;
        FormatJsonButton_Click(this, new RoutedEventArgs());
        check(MarkdownEditor.Text.Contains(Environment.NewLine) && isDirty, "Bewusstes Formatieren rückt JSON ein und markiert Änderungen");
        MarkdownEditor.Undo();
        check(MarkdownEditor.Text == beforeFormat, "JSON-Formatierung ist in einem Schritt rückgängig");
        MarkdownEditor.Text = "{ ungültig";
        FormatJsonButton_Click(this, new RoutedEventArgs());
        check(MarkdownEditor.Text == "{ ungültig" && StatusText.Text.Contains("nicht formatiert"), "Ungültiges JSON bleibt beim Formatieren erhalten");
        MarkdownEditor.Text = beforeFormat;
        check(JsonEditorFormatter.TryFormat("{\r\n\"text\":\"Grüße\"\r\n}", out var crlf, out _) && crlf.Contains("\r\n") && !crlf.Replace("\r\n", "").Contains('\n') && crlf.Contains("Grüße"), "JSON-Formatierung erhält Zeilenende und Umlaute");

        SetMode(false);
        var fileLabels = JsonDocumentRenderer.Render("{\"RELEASE_NOTES.md\":\"Hinweise\",\"ready_directory\":\"Freigabe\",\"app_folder\":\"App\"}", null);
        check(fileLabels.Contains("RELEASE_NOTES.md") && !fileLabels.Contains("RELEASE NOTES.md") && fileLabels.Contains("Freigabeordner") && fileLabels.Contains("App-Ordner"), "Dateinamen bleiben unverändert und bekannte technische Überschriften sind übersetzt");
        var entryHtml = JsonDocumentRenderer.Render("{\"profile\":[{\"name\":\"Daten und Forschung\",\"beschreibung\":\"Beispiel\"},{\"version\":6,\"changes\":[\"A\"]}]}", null);
        check(entryHtml.Contains("json-section-title\">Daten und Forschung") && entryHtml.Contains("json-section-title\">Version 6") && entryHtml.Contains("<details class=\"json-section\">"), "Benannte und verschachtelte Listeneinträge sind übersichtlich benannt und eingeklappt");
        var jsonLinks = new MarkdownDocumentRenderer(jsonPath, new Dictionary<string, Uri>(), "mdreadedit.invalid");
        var safeText = jsonLinks.RenderJsonText("[Info](Ziel.md) [Angriff](javascript:alert) [Netz](file://server.invalid/a.md) <script>test</script>");
        check(safeText.Contains("mdreadedit.invalid") && !safeText.Contains("href=\"javascript:") && !safeText.Contains("href=\"file:") && !safeText.Contains("<script>"), "JSON-Links folgen denselben Sicherheitsgrenzen wie Markdown");
        var oldTheme = isDarkTheme;
        ToggleTheme();
        check(isDarkTheme != oldTheme && File.Exists(SettingsPath), "Design im isolierten Profil speichern");
        // Anschließend eine saubere, echte Vorschau derselben App erstellen.
        foreach (var document in openDocuments) document.IsDirty = false;
        isDirty = false;
        OpenFile(path);
        MarkdownEditor.Text = "# Eine Notiz, zwei Ansichten\n\nMD ReadEdit öffnet Markdown direkt als lesbare Seite. Mit **Strg+E** wechselst du zum Quelltext.\n\n## Heute vornehmen\n\n- [x] Dokument öffnen\n- [x] Änderungen speichern\n- [ ] Nächste Idee festhalten\n\n## Auf einen Blick\n\n| Aktion | Tastenkürzel |\n| --- | --- |\n| Lesen und Bearbeiten | Strg+E |\n| Speichern | Strg+S |\n| Design wechseln | Strg+T |\n\n> Diese Vorschau enthält ausschließlich synthetische Beispieldaten.";
        SaveDocument();
        isDarkTheme = false; ApplyTheme(); SetMode(false);
    }

    internal async Task CaptureCheckPreview(string output, string expectedHeading = "Eine Notiz, zwei Ansichten")
    {
        var completed = new TaskCompletionSource();
        ulong navigation = 0;
        void Starting(object? sender, CoreWebView2NavigationStartingEventArgs e) { navigation = e.NavigationId; }
        void Completed(object? sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (e.NavigationId != navigation) return;
            if (e.IsSuccess) completed.TrySetResult();
            else if (e.WebErrorStatus is not (CoreWebView2WebErrorStatus.OperationCanceled or CoreWebView2WebErrorStatus.ConnectionAborted)) completed.TrySetException(new IOException("Vorschau-Navigation fehlgeschlagen: " + e.WebErrorStatus));
        }
        ReaderView.NavigationStarting += Starting;
        ReaderView.NavigationCompleted += Completed;
        try
        {
            RenderMarkdown();
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var heading = await ReaderView.CoreWebView2.ExecuteScriptAsync("document.querySelector('h1')?.textContent");
            if (System.Text.Json.JsonSerializer.Deserialize<string>(heading) != expectedHeading)
                throw new IOException("Die Vorschau zeigt nicht den aktuellen Beispielinhalt.");
            using var stream = new MemoryStream();
            await ReaderView.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
            stream.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.StreamSource = stream; bitmap.EndInit();
            // WebView2 ist ein natives Kindfenster. Seine echte Aufnahme in die echte WPF-Ansicht einsetzen.
            ReaderPanel.Child = new Image { Source = bitmap, Stretch = Stretch.Fill };
            UpdateLayout();
            var content = (FrameworkElement)Content;
            var image = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth), (int)Math.Ceiling(content.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            image.Render(content);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
            using var file = File.Create(output); encoder.Save(file);
        }
        finally
        {
            ReaderPanel.Child = ReaderView;
            ReaderView.NavigationStarting -= Starting;
            ReaderView.NavigationCompleted -= Completed;
        }
    }

    internal async Task CaptureJsonPreview(string root, string output, Action<bool, string> check)
    {
        var path = Path.Combine(root, "Beispiel.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            name = "Ein langes Dokument mit einem gut lesbaren Titel",
            version = 6,
            binding_framework = "Der gemeinsame Rahmen beschreibt Regeln für die Arbeit.",
            ueberblick = "Ein kurzer Überblick mit echten Umlauten.",
            beschreibung = "Ein längerer Beispieltext zeigt, wie die JSON-Ansicht mehrzeilige Inhalte darstellt. Die Felder bleiben auch bei größeren Dokumenten klar voneinander unterscheidbar.",
            inhalt = new { titel = "Ein Abschnitt", eintraege = new[] { "Erster Eintrag", "Zweiter Eintrag" } }
        }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        foreach (var document in openDocuments) document.IsDirty = false;
        isDirty = false;
        isChangingDocuments = true;
        DocumentTabs.Items.Clear();
        openDocuments.Clear();
        activeDocument = null;
        isChangingDocuments = false;
        OpenFile(path);
        isDarkTheme = true;
        ApplyTheme();
        SetMode(false);
        await CaptureCheckPreview(output, "Ein langes Dokument mit einem gut lesbaren Titel");
        var before = File.ReadAllText(path);
        var toggled = await ReaderView.CoreWebView2.ExecuteScriptAsync("(() => { const section = document.querySelector('.json-section'); if (!section || !section.open) return false; section.querySelector('summary').click(); return !section.open; })()");
        check(toggled == "true" && File.ReadAllText(path) == before, "JSON-Abschnitt lässt sich einklappen, ohne die Datei zu verändern");
    }

    internal void CaptureJsonEditorPreview(string output, Action<bool, string> check)
    {
        var original = MarkdownEditor.Text;
        SetMode(true);
        check(JsonToolbar.Visibility == Visibility.Visible && MarkdownToolbar.Visibility == Visibility.Collapsed, "JSON-Werkzeugleiste ist im Editor sichtbar");
        check(MarkdownEditor.SyntaxHighlighting?.GetNamedColor("Key") is not null, "JSON-Schlüssel besitzen eine eigene Syntaxfarbe");
        var darkColor = MarkdownEditor.SyntaxHighlighting!.GetNamedColor("Key").Foreground!.GetBrush(null).ToString();
        isDarkTheme = false;
        ApplyTheme();
        var lightColor = MarkdownEditor.SyntaxHighlighting!.GetNamedColor("Key").Foreground!.GetBrush(null).ToString();
        check(darkColor != lightColor && MarkdownEditor.Text == original, "Designwechsel erhält JSON-Text und passt die Syntaxfarben an");
        isDarkTheme = true;
        ApplyTheme();
        UpdateLayout();
        var content = (FrameworkElement)Content;
        var image = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth), (int)Math.Ceiling(content.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        image.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(output);
        encoder.Save(file);
    }

    internal async Task CheckJsonLinks(string root, Action<bool, string> check)
    {
        var target = Path.Combine(root, "JSON-Ziel.md");
        var source = Path.Combine(root, "JSON-Links.json");
        File.WriteAllText(target, "# Bewusst geöffnetes Ziel");
        File.WriteAllText(source, JsonSerializer.Serialize(new { hinweis = "Siehe [Ziel](JSON-Ziel.md)." }));
        OpenFile(source);
        await WaitForReaderText("JSON-Dokument");
        check(currentFilePath == source && !openDocuments.Any(d => d.FilePath == target), "JSON-Link öffnet sein Ziel nicht automatisch");
        await ClickReaderLink();
        await WaitForReaderText("Bewusst geöffnetes Ziel");
        check(currentFilePath == target, "Relativer JSON-Link öffnet das Ziel erst nach einem Klick");
        foreach (var document in openDocuments) document.IsDirty = false;
        isDirty = false;
    }

    internal async Task CheckReaderLinks(string root, Action<bool, string> check)
    {
        var json = Path.Combine(root, "Verlinkte Daten.json");
        var specialJson = Path.Combine(root, "Daten & Grüße #1.JSON");
        var original = "{\"Beispiel\":\"Grüße\"}";
        File.WriteAllText(json, original);
        File.WriteAllText(specialJson, original);
        var folder = Directory.CreateDirectory(Path.Combine(root, "Unterordner")).FullName;
        var cases = new[]
        {
            (root, "[JSON öffnen](<Verlinkte Daten.json>)", json, "Relativer JSON-Link mit Leerzeichen"),
            (root, "[JSON öffnen](Daten%20%26%20Gr%C3%BC%C3%9Fe%20%231.JSON)", specialJson, "Umlaute, Sonderzeichen und große Dateiendung"),
            (folder, "[JSON öffnen](../Verlinkte%20Daten.json)", json, "Relativer JSON-Link aus einem Unterordner"),
            (root, $"[JSON öffnen]({new Uri(json).AbsoluteUri})", json, "Expliziter file:-Link"),
            (root, $"<a href=\"{json}\">JSON öffnen</a>", json, "Absoluter Windows-Dateipfad")
        };
        var firstMarkdown = Path.Combine(root, "Links0.md");
        try
        {
            for (var index = 0; index < cases.Length; index++)
            {
                var (directory, link, target, label) = cases[index];
                var markdown = Path.Combine(directory, $"Links{index}.md");
                var heading = $"Linkprüfung {index}";
                File.WriteAllText(markdown, $"# {heading}\n\n{link}");
                OpenFile(markdown);
                await WaitForReaderText(heading);
                await ClickReaderLink();
                await WaitForReaderText("JSON-Dokument");
                check(currentFilePath == target && IsJsonDocument && !isEditorVisible, label + " öffnet sich per Klick intern");
                var content = await ReaderView.CoreWebView2.ExecuteScriptAsync("document.querySelector('.json-tree').textContent");
                check(JsonSerializer.Deserialize<string>(content)!.Contains("Grüße"), "Verlinkter JSON-Inhalt ist im Reader sichtbar");
            }
            var count = openDocuments.Count;
            SetMode(true);
            MarkdownEditor.Text = "{\"Beispiel\":\"Ungespeicherte Änderung\"}";
            OpenFile(firstMarkdown);
            await WaitForReaderText("Linkprüfung 0");
            await ClickReaderLink();
            await WaitForReaderText("JSON-Dokument");
            check(openDocuments.Count == count && currentFilePath == json && isDirty && MarkdownEditor.Text.Contains("Ungespeicherte Änderung"),
                "Erneuter Linkklick aktiviert denselben Tab und erhält ungespeicherte Änderungen");
            check(File.ReadAllText(json) == original && File.ReadAllText(specialJson) == original, "Linkklick verändert keine Quelldateien");

            var blocked = Path.Combine(root, "GesperrteLinks.md");
            File.WriteAllText(blocked, "# Gesperrte Links\n\n[Programm](niemals-starten.exe)\n\n[Netzwerk](file://server.invalid/share/Daten.json)\n\n[Netzwerk kodiert](%5c%5cserver.invalid%5cshare%5cDaten.json)\n\n[Skript](javascript:alert%281%29)");
            OpenFile(blocked);
            await WaitForReaderText("Gesperrte Links");
            var links = await ReaderView.CoreWebView2.ExecuteScriptAsync("Array.from(document.querySelectorAll('a')).slice(1).every(a => !a.hasAttribute('href'))");
            check(links == "true", "Netzwerk- und Skriptlinks bleiben ohne navigierbares Ziel");
            await ClickReaderLink();
            for (var attempt = 0; attempt < 100 && !StatusText.Text.Contains("Sicherheitsgründen"); attempt++) await Task.Delay(50);
            check(currentFilePath == blocked && StatusText.Text.Contains("Sicherheitsgründen"), "Ausführbare Dateilinks bleiben auch beim echten Klick gesperrt");
        }
        finally
        {
            foreach (var document in openDocuments) document.IsDirty = false;
            isDirty = false;
            OpenFile(Path.Combine(root, "Notiz.md"));
        }
    }

    private async Task WaitForReaderText(string expected)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var text = await ReaderView.CoreWebView2.ExecuteScriptAsync("document.querySelector('h1')?.textContent");
            if (JsonSerializer.Deserialize<string>(text) == expected) return;
            await Task.Delay(50);
        }
        throw new IOException("Reader zeigt den erwarteten Inhalt nicht: " + expected);
    }

    private async Task ClickReaderLink()
    {
        var bounds = await ReaderView.CoreWebView2.ExecuteScriptAsync("(() => { const r = document.querySelector('a').getBoundingClientRect(); return { x: r.x + r.width / 2, y: r.y + r.height / 2 }; })()");
        using var coordinates = JsonDocument.Parse(bounds);
        var x = coordinates.RootElement.GetProperty("x").GetDouble();
        var y = coordinates.RootElement.GetProperty("y").GetDouble();
        foreach (var type in new[] { "mouseMoved", "mousePressed", "mouseReleased" })
            await ReaderView.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
                JsonSerializer.Serialize(new { type, x, y, button = "left", clickCount = 1 }));
    }

    internal void FinishChecks()
    {
        foreach (var document in openDocuments) document.IsDirty = false;
        isDirty = false;
        Close();
    }
}
