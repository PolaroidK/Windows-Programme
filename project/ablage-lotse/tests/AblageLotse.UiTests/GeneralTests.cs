using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AblageLotse.App;
using AblageLotse.Core;

namespace AblageLotse.UiTests;

/// <summary>Fenster, Dialoge, Navigation, Import und Vorschau.</summary>
internal sealed class GeneralTests(MainWindow window) : MainWindowDriver(window)
{
    public async Task RunAsync()
    {
        if (repository == null) throw new InvalidOperationException("Kein Testarchiv verbunden.");
        void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        void CaptureDialog(Window dialog, string name, int width, int height)
        {
            var content = Rendering.Prepare(dialog, width, height);
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            var background = new DrawingVisual(); using (var drawing = background.RenderOpen()) drawing.DrawRectangle((Brush)FindResource("CanvasBrush"), null, new Rect(0, 0, width, height));
            bitmap.Render(background); bitmap.Render(content);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var output = File.Create(Path.Combine(settingsStore.DirectoryPath, name + ".png")); encoder.Save(output);
        }
        Check(FontSize == 14 && Foreground is SolidColorBrush foreground && foreground.Color == ((SolidColorBrush)FindResource("TextBrush")).Color, "Designsystem nicht übernommen.");
        Check(RestoreCollectionsButton.IsEnabled, "Wiederherstellung ist nach dem Verbinden ohne vorherigen Vorgang gesperrt.");
        Check(WindowStyle == WindowStyle.None && WindowFrame.GetEnabled(main), "Eigene Titelleiste fehlt.");
        Rendering.Prepare(main, 1360, 900); SetBusy(true); UpdateLayout();
        AreaList.ApplyTemplate();
        Check(AreaList.Template.FindName("ListSurface", AreaList) is Border { Background: SolidColorBrush surface } && surface.Color.A == 0, "Gesperrte Navigation fällt auf eine weiße Standardfläche zurück.");
        Check(!AreaList.IsEnabled && !NewFolderButton.IsEnabled && !RestoreCollectionsButton.IsEnabled && ((Button)Template.FindName("MinimizeButton", main)).IsEnabled, "Fenstersteuerung oder Ordneraktion im gesperrten Zustand fehlerhaft.");
        SetBusy(false);
        Check(NewFolderButton.IsEnabled && FileGrid.ContextMenu.Items.Contains(NewFolderMenuItem), "Button oder Kontextaktion für neue Ordner fehlt.");
        Navigate(""); PrepareFolderContext(null);
        Check(NewCollectionMenuItem.Visibility == Visibility.Visible && (string)NewCollectionMenuItem.Header == "Neue Ablage erstellen" && NewFolderMenuItem.Visibility == Visibility.Collapsed,
            "Die Übersicht bietet keine direkte Aktion für eine neue Ablage.");
        Check(RestoreCollectionsMenuItem.Visibility == Visibility.Visible && RestoreCollectionsButton.IsEnabled, "Wiederherstellung fehlt in Übersicht oder Seitenleiste.");
        var emptyRestore = new RestoreCollectionWindow(repository, []);
        Check(!emptyRestore.RestoreButton.IsEnabled && !emptyRestore.NameBox.IsEnabled && emptyRestore.CloseButton.IsDefault && emptyRestore.CloseButton.IsCancel,
            "Leere Wiederherstellung erlaubt eine Aktion oder verliert den sicheren Standard.");
        CaptureDialog(emptyRestore, "Ablage-wiederherstellen-leer", 680, 510); emptyRestore.Close();
        var restorationRules = new RuleEngine();
        restorationRules.Rules.Add(new() { Name = "Bewusst deaktiviert", Match = "SynthetischerBegriff", Area = "Reisen und Urlaub", Enabled = false });
        var restoreDialog = new RestoreCollectionWindow(repository, [
            new("Reisen und Urlaub", new DateTime(2026, 11, 14, 10, 30, 0), new(repository.Resolve("Reisen und Urlaub"), "synthetisch")),
            new("Fotoprojekte", new DateTime(2026, 11, 12, 16, 15, 0), new(repository.Resolve("Fotoprojekte"), "synthetisch-zwei"))], restorationRules);
        Check(restoreDialog.UntrackedRules.Visibility == Visibility.Visible && !restoreDialog.IncludeUntracked, "Ältere oder zuvor ausgeschaltete Zuordnungen werden ohne ausdrückliche Auswahl aktiviert.");
        Check(restoreDialog.RestoreButton.IsEnabled && !restoreDialog.RestoreButton.IsDefault && WindowFrame.GetEnabled(restoreDialog), "Wiederherstellungsdialog verliert Aktion oder gestalteten Rahmen.");
        Check(restoreDialog.Entries.Columns[1].SortMemberPath == "DeletedAt", "Löschzeit wird als Anzeigetext statt als Zeitpunkt sortiert.");
        CaptureDialog(restoreDialog, "Ablage-wiederherstellen", 680, 510);
        Check(restoreDialog.UntrackedRules.Foreground == (Brush)FindResource("TextBrush"), "Zusatzoption übernimmt nicht die lesbare Schriftfarbe des Farbschemas.");
        Check(restoreDialog.Entries.Columns[0].ActualWidth >= 350 && Descendants<TextBlock>(restoreDialog.Entries).Any(text => text.Text == "Reisen und Urlaub"),
            "Die Wiederherstellungsliste zeigt die Ablagenamen nicht an.");
        restoreDialog.NameBox.Text = "Knuddels";
        Check(!restoreDialog.RestoreButton.IsEnabled && restoreDialog.Error.Text.Contains("vergeben"), "Belegter Ablagename wird im Dialog nicht erklärt.");
        restoreDialog.NameBox.Text = "../Fremd";
        Check(!restoreDialog.RestoreButton.IsEnabled && restoreDialog.Error.Text.Length > 0, "Ungültiger Wiederherstellungsname wird akzeptiert.");
        restoreDialog.NameBox.Text = "Eingang";
        Check(!restoreDialog.RestoreButton.IsEnabled, "Geschützter Wiederherstellungsname wird akzeptiert.");
        restoreDialog.NameBox.Text = "Gerettete Grüße";
        Check(restoreDialog.RestoreButton.IsEnabled && restoreDialog.TargetName == "Gerettete Grüße", "Alternativer Wiederherstellungsname fehlt.");
        restoreDialog.UntrackedRules.IsChecked = true;
        Check(restoreDialog.IncludeUntracked, "Ausdrückliche Auswahl älterer Zuordnungen fehlt.");
        restoreDialog.Entries.SelectedIndex = 1;
        Check(restoreDialog.NameBox.Text == "Fotoprojekte", "Auswahlwechsel verwendet den falschen Ablagenamen.");
        Check(!restoreDialog.IncludeUntracked && restoreDialog.UntrackedRules.Visibility == Visibility.Collapsed, "Zusatzfreigabe wird ungefragt auf eine andere Ablage übernommen.");
        Check(restoreDialog.DialogResult != true && !restoreDialog.IsVisible, "Wiederherstellung wurde ohne Benutzeraktion bestätigt."); restoreDialog.Close();
        PrepareFolderContext(FileGrid.Items.Cast<ArchiveEntry>().Single(e => e.RelativePath == "Knuddels"));
        Check(NewCollectionMenuItem.Visibility == Visibility.Visible && NewFolderMenuItem.Visibility == Visibility.Visible,
            "Beim Rechtsklick auf ein Thema fehlen neue Ablage oder Unterordner.");
        Check(DeleteCollectionMenuItem.Visibility == Visibility.Visible && DeleteCollectionMenuItem.IsEnabled, "Ablage löschen fehlt im Rechtsklickmenü.");
        foreach (var fixedArea in new[] { "Eingang", "Archiv" })
        {
            PrepareFolderContext(FileGrid.Items.Cast<ArchiveEntry>().Single(e => e.RelativePath == fixedArea));
            Check(DeleteCollectionMenuItem.Visibility == Visibility.Collapsed, "Feste Ablagen bieten Löschen an.");
        }
        PrepareFolderContext(null);
        Check(DeleteCollectionMenuItem.Visibility == Visibility.Collapsed, "Freie Fläche bietet Ablage löschen an.");
        var deletionDialog = new DeleteCollectionWindow(new("Reisen und Urlaub", 42, 3, "synthetisch"));
        Check(deletionDialog.CancelButton.IsDefault && deletionDialog.CancelButton.IsCancel && !deletionDialog.ConfirmButton.IsDefault,
            "Die Rückfrage wählt Löschen statt Abbrechen vor.");
        CaptureDialog(deletionDialog, "Ablage-loeschen", 570, 440);
        Check(!deletionDialog.IsVisible && deletionDialog.DialogResult != true && WindowFrame.GetEnabled(deletionDialog), "Die Löschrückfrage bestätigt ohne Benutzeraktion oder verliert den gestalteten Rahmen.");
        deletionDialog.Close();
        var collectionDialog = new NewFolderWindow(directories, "Knuddels/Radio", true);
        Check(collectionDialog.ParentFolder == "" && collectionDialog.Title == "Neue Ablage erstellen" && !Descendants<ComboBox>((DependencyObject)collectionDialog.Content).Any(),
            "Neue Ablage verlangt eine Zielauswahl oder übernimmt einen angeklickten Ordner.");
        var collectionName = Descendants<TextBox>((DependencyObject)collectionDialog.Content).Single();
        collectionName.Text = "Reisen und Urlaub";
        CaptureDialog(collectionDialog, "Neue-Ablage", 540, 260);
        collectionName.Text = "AblageLotse";
        Descendants<Button>((DependencyObject)collectionDialog.Content).Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(Descendants<TextBlock>((DependencyObject)collectionDialog.Content).Any(t => t.Text.Contains("reserviert", StringComparison.Ordinal)), "Reservierter Ablagename wird nicht im Dialog erklärt.");
        collectionName.Text = "Neue Ablage Grüße " + Guid.NewGuid().ToString("N")[..8];
        await CreateFolderAsync(collectionDialog.ParentFolder, collectionDialog.FolderName);
        Check(currentFolder == "" && FileGrid.SelectedItem is ArchiveEntry { IsDirectory: true } createdCollection && createdCollection.RelativePath == collectionDialog.FolderName && repository.Areas.Contains(collectionDialog.FolderName),
            "Neue Ablage erscheint nicht unmittelbar in der Übersicht und Themenauswahl.");
        File.Delete(repository.Resolve(collectionDialog.FolderName + "/.ablagelotse-folder")); Directory.Delete(repository.Resolve(collectionDialog.FolderName));
        collectionDialog.Close(); await RefreshAndIndexAsync();
        Navigate("Knuddels/Radio");
        PrepareFolderContext(FileGrid.Items.Cast<ArchiveEntry>().Single(e => e.Name == "Sendung"));
        Check(DeleteCollectionMenuItem.Visibility == Visibility.Collapsed, "Ein Unterordner wird als löschbare Ablage behandelt.");
        Check(RestoreCollectionsMenuItem.Visibility == Visibility.Collapsed, "Wiederherstellung wird als Unterordneraktion angeboten.");
        Check(NewCollectionMenuItem.Visibility == Visibility.Collapsed && NewFolderMenuItem.Visibility == Visibility.Visible, "Im Themenordner fehlt die normale Unterordneraktion.");
        Check(contextFolder == "Knuddels/Radio/Sendung" && (string)NewFolderMenuItem.Header == "Neuer Unterordner …", "Kontextaktion verwendet den angeklickten Ordner nicht als Ziel.");
        PrepareFolderContext(null);
        Check(contextFolder == "Knuddels/Radio" && (string)NewFolderMenuItem.Header == "Neuer Ordner …", "Freie Fläche verwendet nicht den geöffneten Ordner.");
        var newFolderDialog = new NewFolderWindow(directories, "Knuddels/Radio");
        Check(newFolderDialog.ParentFolder == "Knuddels/Radio", "Ziel für neue Unterordner fehlt.");
        CaptureDialog(newFolderDialog, "Neuer-Ordner", 540, 340);
        var folderInput = Descendants<TextBox>((DependencyObject)newFolderDialog.Content).Single(t => System.Windows.Automation.AutomationProperties.GetName(t) == "Ordnername");
        folderInput.Text = "Ungültig/Ordner";
        Descendants<Button>((DependencyObject)newFolderDialog.Content).Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(Descendants<TextBlock>((DependencyObject)newFolderDialog.Content).Any(t => t.Text.StartsWith("Bitte einen gültigen Ordnernamen", StringComparison.Ordinal)), "Ungültiger Ordnername wird nicht im Dialog erklärt.");
        newFolderDialog.Close();
        var message = new MessageWindow("Auf GitHub sind gerade weitere Änderungen eingetroffen. Bitte erneut abgleichen; die lokale Sicherung bleibt erhalten.", "Abgleichen", MessageBoxButton.OK);
        CaptureDialog(message, "Meldung", 540, 260);
        Check(!message.IsVisible && message.WindowStyle == WindowStyle.None, "Meldung verwendet den Windows-Standardrahmen."); message.Close();
        Navigate("");
        Check(FileGrid.Items.Count == repository.Areas.Length && FileGrid.Items.Cast<ArchiveEntry>().All(e => e.IsDirectory), "Übersicht muss die Themen zeigen.");
        Navigate("Radio");
        Check(FileGrid.Items.Cast<ArchiveEntry>().All(e => ArchiveBrowser.Parent(e.RelativePath) == "Radio"), "Unterordner wurden flach aufgelöst.");
        SearchBox.Text = "SPCast";
        Check(FileGrid.Items.Count == 1, "Suche im Bereich fehlgeschlagen.");
        FileGrid.SelectedIndex = 0;
        Check(selected != null && DetailsPanel.Visibility == Visibility.Visible, "Dateidetails fehlen.");
        Check(UseTemplateButton.Visibility == Visibility.Visible, "Kopieraktion fehlt bei einer einzelnen Datei.");
        using (var view = new PreviewWindow(selected!.Name, selected.FullPath, selected.Size))
        {
            await view.LoadAsync(); Check(view.TextContent.Contains("Handbuch", StringComparison.Ordinal), "Textvorschau fehlt.");
            CaptureDialog(view, "Vorschau", 800, 550);
        }
        var assignment = new AssignmentWindow(selected!, directories, 1);
        Check(assignment.Area == "Radio" && assignment.AreaLabel == "Radio", "Bereichsanzeige fehlerhaft.");
        CaptureDialog(assignment, "Zuordnung", 480, 430);
        Check(Descendants<ComboBox>((DependencyObject)assignment.Content).Single().Text == "Radio", "Zielordner wird nicht als Klartext dargestellt.");
        assignment.Close();
        var unicodeAssignment = new AssignmentWindow(new("Grüße.md", "Radio/Grüße März/Grüße.md", "Radio", 0, DateTime.UtcNow), ["Radio/Grüße März"], 1);
        Check(unicodeAssignment.Folder == "Grüße März", "Zuordnung verändert den Namen eines Umlautordners."); unicodeAssignment.Close();
        var sourceDirectory = Path.Combine(settingsStore.DirectoryPath, "imports"); Directory.CreateDirectory(sourceDirectory);
        var source = Path.Combine(sourceDirectory, "Neue-Hilfe.txt"); await File.WriteAllTextAsync(source, "Synthetischer zusätzlicher Import");
        await main.ImportAsync([source], false);
        Check(File.Exists(repository.Resolve("Radio/Neue-Hilfe.txt")) && File.Exists(source), "Import fehlgeschlagen.");
        var unicodeSource = Path.Combine(sourceDirectory, "Grüße März Hilfe.md"); await File.WriteAllTextAsync(unicodeSource, "Synthetischer Import mit Umlauten");
        await main.ImportAsync([unicodeSource], false);
        Check(File.Exists(repository.Resolve("Radio/Grüße März Hilfe.md")) && File.Exists(unicodeSource), "Import verändert den Umlaut-Dateinamen.");
        Check(!ArchiveAreas.All.Any(a => File.Exists(repository.Resolve(a + "/README.md")) || File.Exists(repository.Resolve(a + "/INDEX.md"))), "Import erzeugt zusätzliche Übersichtsdateien.");
        var imagePath = repository.Resolve("Radio/Beispielbild.png");
        var pixels = new byte[16 * 16 * 4]; for (var p = 0; p < pixels.Length; p += 4) { pixels[p] = 60; pixels[p + 1] = 90; pixels[p + 2] = 150; pixels[p + 3] = 255; }
        var image = BitmapSource.Create(16, 16, 96, 96, PixelFormats.Bgra32, null, pixels, 16 * 4);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image)); using (var stream = File.Create(imagePath)) png.Save(stream);
        var folderName = "Grüße Bilder " + Guid.NewGuid().ToString("N")[..8];
        Navigate("Knuddels/Radio"); SearchBox.Text = "Keine Treffer";
        await CreateFolderAsync("Knuddels/Radio", folderName);
        var createdFolder = "Knuddels/Radio/" + folderName;
        Check(currentFolder == "Knuddels/Radio" && SearchBox.Text == "" && FileGrid.SelectedItem is ArchiveEntry { IsDirectory: true } folderEntry && folderEntry.RelativePath == createdFolder, "Neuer Ordner ist nach der Anlage nicht sichtbar ausgewählt.");
        await RefreshAndIndexAsync(); ActivateEntry();
        Check(currentFolder == createdFolder && FileGrid.Items.Count == 0, "Neu angelegter leerer Ordner lässt sich nicht öffnen.");
        var imageFile = files.Single(f => f.FullPath == imagePath);
        var assignmentToNewFolder = new AssignmentWindow(imageFile, directories, 1);
        var areaPicker = Descendants<ComboBox>((DependencyObject)assignmentToNewFolder.Content).First();
        Check(Descendants<ComboBox>((DependencyObject)assignmentToNewFolder.Content).Last().Items.Cast<string>().Contains("Knuddels/Radio/" + folderName), "Neuer Ordner fehlt beim Zuordnen einer Datei.");
        assignmentToNewFolder.Close();
        await repository.MoveAsync(imageFile, "Knuddels", "Radio/" + folderName);
        await RefreshAndIndexAsync();
        Check(FileGrid.Items.Cast<ArchiveEntry>().Single().Name == "Beispielbild.png", "Datei lässt sich nicht in den neuen Ordner verschieben.");
        await repository.MoveAsync(files.Single(f => f.RelativePath == createdFolder + "/Beispielbild.png"), "Radio", "");
        File.Delete(repository.Resolve(createdFolder + "/.ablagelotse-folder"));
        Directory.Delete(Path.Combine(repository.Root, createdFolder));
        await File.WriteAllTextAsync(repository.Resolve("Eingang/Externe-Notiz.txt"), "Synthetische externe Änderung");
        await RefreshAndIndexAsync();
        Check(files.Any(f => f.Name == "Externe-Notiz.txt"), "Externe Änderung fehlt.");
        using (var view = new PreviewWindow("Beispielbild.png", imagePath, new FileInfo(imagePath).Length))
        { await view.LoadAsync(); Check(view.HasImage, "Bildvorschau fehlt."); }
        var nested = repository.Resolve("Radio/Navigation/Unterordner/Probe.txt"); Directory.CreateDirectory(Path.GetDirectoryName(nested)!); await File.WriteAllTextAsync(nested, "Navigation");
        await RefreshAndIndexAsync(); Navigate("Radio/Navigation/Unterordner");
        Check(FileGrid.Items.Count == 1 && FileGrid.Items[0] is ArchiveEntry { Name: "Probe.txt" }, "Ordnernavigation fehlgeschlagen.");
        GoUp(); Check(currentFolder == "Radio/Navigation", "Zurücknavigation fehlgeschlagen.");
        Navigate("Radio/Navigation/Unterordner");
        File.Delete(nested); Directory.Delete(Path.GetDirectoryName(nested)!); await RefreshAndIndexAsync();
        Check(currentFolder == "Radio/Navigation", "Übergeordneter Ordner ging beim Aktualisieren verloren.");
        Navigate("");
        Check(!files.Any(f => f.RelativePath.StartsWith("AblageLotse/", StringComparison.Ordinal)), "Programmverzeichnis indiziert.");
        Navigate("Knuddels"); FileGrid.SelectedItem = FileGrid.Items.Cast<ArchiveEntry>().First(e => e.Name == "Checkliste.md");
        Check(UseTemplateButton.Visibility == Visibility.Visible && selected != null, "Vorlagenaktion fehlt.");
        var template = selected!; var original = await File.ReadAllBytesAsync(template.FullPath);
        var destination = Path.Combine(sourceDirectory, "Checkliste Grüße - " + Guid.NewGuid().ToString("N") + ".md");
        await CreateTemplateCopyAsync(template, destination);
        Check(lastCopy == destination && OpenCopyButton.Visibility == Visibility.Visible, "Aktion zum Öffnen der Kopie fehlt.");
        Check((await File.ReadAllBytesAsync(destination)).SequenceEqual(original) && (await File.ReadAllBytesAsync(template.FullPath)).SequenceEqual(original), "Vorlagenkopie hat den Inhalt verändert.");
        Navigate("");
        SetStatus("Bereit.");
    }
}
