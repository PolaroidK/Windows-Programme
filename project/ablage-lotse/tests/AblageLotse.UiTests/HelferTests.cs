using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AblageLotse.App;
using AblageLotse.Core;

namespace AblageLotse.UiTests;

/// <summary>Helfer statt Last: Zugänge oben und geschützt, Projektunterordner, Bildvorschläge beim Import und der Namenshinweis.</summary>
internal sealed class HelferTests(MainWindow window) : MainWindowDriver(window)
{
    public async Task RunAsync()
    {
        static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

        // Zugänge: fest oben, nur extern, ohne Vorschau, im Suchtreffer erkennbar.
        await File.WriteAllTextAsync(repository.Resolve("Zugänge/Apple Dev ID.json"), "{\"geheim\":\"SynthetischerGeheimwert\"}");
        await RefreshAndIndexAsync(); Navigate("");
        Check(AreaList.Items.Cast<ListBoxItem>().Select(i => (string)i.Tag).Skip(3).First() == ArchiveAreas.Access, "Zugänge steht nicht oben in der Seitenleiste.");
        Navigate(ArchiveAreas.Access);
        FileGrid.SelectedItem = FileGrid.Items.Cast<ArchiveEntry>().First(e => e.Name == "Apple Dev ID.json");
        await DetailsPreview.LoadAsync(repository.Resolve("Zugänge/Apple Dev ID.json"), 40);
        Check(OpenButton.Content is "Öffnen" && !DetailsPreview.TextContent.Contains("SynthetischerGeheimwert") && DetailsPreview.TextContent.Contains("Geschützt"), "Zugang wird intern gezeigt oder bearbeitet.");
        Navigate(""); SearchBox.Text = "Apple";
        Check(FileGrid.Items.Cast<ArchiveEntry>().Single() is { Name: "Apple Dev ID.json" } hit && hit.SearchHint.StartsWith("Zugang"), "Zugang im Suchtreffer nicht erkennbar.");
        SearchBox.Text = "SynthetischerGeheimwert";
        Check(FileGrid.Items.Count == 0, "Inhalt eines Zugangs ist durchsuchbar.");
        SearchBox.Text = "";

        // Projektordner: Häkchen standardmäßig aus, auf Wunsch mit Bilder und Prompts.
        var dialog = new NewFolderWindow(session.Folders, "", newCollection: true);
        Check(dialog.Subfolders.IsChecked == false && dialog.Subfolders.IsVisible == false, "Häkchen für Unterordner fehlt oder ist vorbelegt."); dialog.Close();
        await CreateFolderAsync("Knuddels", "Ohne Unterordner");
        Check(!Directory.Exists(repository.Resolve("Knuddels/Ohne Unterordner/Bilder")), "Unterordner entstehen ungefragt.");
        await main.CreateFolderAsync("Knuddels", "MischWerk", withSubfolders: true);
        Check(Directory.Exists(repository.Resolve("Knuddels/MischWerk/Bilder")) && Directory.Exists(repository.Resolve("Knuddels/MischWerk/Prompts")), "Projektunterordner fehlen.");

        // Bildvorschlag: sichtbar, nur nach Bestätigung. Eigene Bildinhalte, damit der Import sie nicht als bereits vorhandene Duplikate überspringt.
        static void WriteImage(string path, byte shade)
        {
            var image = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Gray8, null, new byte[] { shade, shade, shade, shade }, 2);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
            using var stream = File.Create(path); png.Save(stream);
        }
        var source = Path.Combine(settingsStore.DirectoryPath, "import-helfer"); Directory.CreateDirectory(source);
        WriteImage(Path.Combine(source, "Banner.png"), 40);
        await File.WriteAllTextAsync(Path.Combine(source, "Konzept.md"), "# Konzept");
        WriteImage(Path.Combine(source, "Zweites Banner.png"), 200);
        var questions = new List<string>(); var previous = AppMessage.Interceptor;
        try
        {
            Navigate("Knuddels/MischWerk");
            AppMessage.Interceptor = (message, title) => { questions.Add(title + ": " + message); return MessageBoxResult.Yes; };
            await main.ImportAsync([Path.Combine(source, "Banner.png"), Path.Combine(source, "Konzept.md")], false);
            Check(questions.Count == 1 && questions[0].Contains("Banner.png") && questions[0].Contains("Bilder") && !questions[0].Contains("Konzept.md"), "Bildvorschlag ist nicht sichtbar oder fragt Nicht-Bilder.");
            Check(File.Exists(repository.Resolve("Knuddels/MischWerk/Bilder/Banner.png")) && File.Exists(repository.Resolve("Knuddels/MischWerk/Konzept.md")), "Bestätigter Vorschlag wurde nicht befolgt.");
            AppMessage.Interceptor = (message, title) => { questions.Add(title + ": " + message); return MessageBoxResult.No; };
            await main.ImportAsync([Path.Combine(source, "Zweites Banner.png")], false);
            Check(questions.Count == 2 && File.Exists(repository.Resolve("Knuddels/MischWerk/Zweites Banner.png")), "Abgelehnter Vorschlag wurde trotzdem befolgt.");
        }
        finally { AppMessage.Interceptor = previous; }

        // Namenshinweis: einmalig, wegklickbar, keine Sperre.
        Check(NameHint.Visibility == Visibility.Collapsed, "Namenshinweis erscheint ohne Anlass.");
        await CreateFolderAsync("Knuddels", "Spiele (offen)");
        Check(Directory.Exists(repository.Resolve("Knuddels/Spiele (offen)")), "Statuswort sperrt die Ordneranlage.");
        Check(NameHint.Visibility == Visibility.Visible && NameHintText.Text.Contains("„offen“"), "Namenshinweis fehlt.");
        NameHintButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Check(NameHint.Visibility == Visibility.Collapsed && settingsStore.Load().NameHintDismissed, "Hinweis lässt sich nicht dauerhaft wegklicken.");
        await CreateFolderAsync("Knuddels", "Logo final");
        Check(NameHint.Visibility == Visibility.Collapsed, "Weggeklickter Hinweis erscheint erneut.");
    }
}
