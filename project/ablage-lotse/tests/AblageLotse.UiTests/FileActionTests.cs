using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AblageLotse.App;
using AblageLotse.Core;

namespace AblageLotse.UiTests;

/// <summary>Auswahl, Bearbeiten, Löschen, Rückgängig, Favoriten und Fassungen.</summary>
internal sealed class FileActionTests(MainWindow window) : MainWindowDriver(window)
{
    public async Task RunAsync()
    {
        if (repository == null) throw new InvalidOperationException("Kein Testarchiv verbunden.");
        void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var first = "Radio/Aktion Grüße " + suffix + ".md"; var second = "Radio/Aktion zwei " + suffix + ".md";
        await File.WriteAllTextAsync(repository.Resolve(first), "Erste Zeile\r\nGrüße"); await File.WriteAllTextAsync(repository.Resolve(second), "Zweiter Inhalt mit mehr Text");
        await RefreshAndIndexAsync(); Navigate("Radio");
        ArchiveEntry Entry(string path) => FileGrid.Items.Cast<ArchiveEntry>().Single(e => e.RelativePath == path);
        FileGrid.SelectedItems.Add(Entry(first)); FileGrid.SelectedItems.Add(Entry(second));
        var third = "Radio/Aktion drei " + suffix + ".md"; await File.WriteAllTextAsync(repository.Resolve(third), "x");
        await RefreshAndIndexAsync();
        Check(SelectedPaths().Order().SequenceEqual(new[] { first, second }.Order()), "Bestandsabgleich verliert die Mehrfachauswahl.");
        var shown = FileGrid.ItemsSource; await RefreshAndIndexAsync();
        Check(ReferenceEquals(shown, FileGrid.ItemsSource), "Unveränderter Bestand baut die Liste neu auf.");
        main.SortBy(ArchiveSort.Size, true);
        var sizes = FileGrid.Items.Cast<ArchiveEntry>().Where(e => !e.IsDirectory).Select(e => e.SortSize).ToArray();
        Check(sizes.SequenceEqual(sizes.OrderDescending()) && SizeColumn.SortDirection != null, "Größe wird nicht als Zahl sortiert.");
        File.Delete(repository.Resolve(third)); await RefreshAndIndexAsync();
        Check(SizeColumn.SortDirection != null, "Bestandsabgleich verliert die Sortierung.");
        main.SortBy(ArchiveSort.None, false);
        FileGrid.SelectedItem = Entry(first); await DetailsPreview.LoadAsync(repository.Resolve(first), 20);
        Check(DetailsPreview.TextContent.Contains("Grüße") && OpenButton.Content is "Bearbeiten", "Eingebettete Vorschau oder Bearbeiten fehlt.");
        TypeFilter.SelectedIndex = (int)ArchiveFilter.Images;
        Check(FileGrid.Items.Cast<ArchiveEntry>().All(e => e.File?.Type == "Bild"), "Bildfilter zeigt andere Dateien."); Navigate("Radio");
        Check(TypeFilter.SelectedIndex == 0, "Ordnerwechsel behält einen versteckten Filter.");
        var editor = new EditorWindow(repository, first, () => { });
        await editor.LoadAsync(); editor.Editor.Text += "\nneu";
        Check(editor.IsDirty && await editor.SaveAsync() && !editor.IsDirty && await File.ReadAllTextAsync(repository.Resolve(first)) == "Erste Zeile\r\nGrüße\r\nneu", "Bearbeiten speichert Text oder Zeilenenden falsch.");
        Rendering.Prepare(editor, 900, 600); editor.Close();
        await RefreshAndIndexAsync();
        await RecycleAsync([first, second]);
        Check(!File.Exists(repository.Resolve(first)) && !File.Exists(repository.Resolve(second)) && !files.Any(f => f.RelativePath == first) && undo.CanUndo, "Löschen entfernt die Auswahl nicht.");
        await UndoAsync();
        Check((await File.ReadAllTextAsync(repository.Resolve(first))).EndsWith("neu") && File.Exists(repository.Resolve(second)) && files.Any(f => f.RelativePath == first), "Rückgängig stellt gelöschte Dateien nicht wieder her.");
        await MoveDroppedEntriesAsync([first], "Knuddels");
        Check(File.Exists(repository.Resolve("Knuddels/" + Path.GetFileName(first))), "Verschieben fehlgeschlagen.");
        await UndoAsync(); Check(File.Exists(repository.Resolve(first)), "Rückgängig verschiebt nicht zurück.");
        await RenameAsync(first, "Umbenannt " + suffix + ".md"); await UndoAsync();
        Check(File.Exists(repository.Resolve(first)), "Rückgängig setzt den Namen nicht zurück.");
        Navigate("Radio"); FileGrid.SelectedItem = Entry(first); ToggleFavorites();
        Check(Entry(first).IsFavorite && new Favorites(settingsStore.FavoritesPath(repository.Root)).Contains(first), "Favorit wird nicht angezeigt oder gespeichert.");
        AreaList.SelectedItem = FavoritesItem;
        Check(ViewTitle.Text == "Favoriten" && FileGrid.Items.Cast<ArchiveEntry>().Single().RelativePath == first && AreaList.SelectedItem == FavoritesItem, "Favoritenansicht ist falsch.");
        Check(DropTarget(FavoritesItem).Folder == null, "Favoriten gelten als Zielordner.");
        await MoveDroppedEntriesAsync([first], "Knuddels");
        Check(favorites!.Contains("Knuddels/" + Path.GetFileName(first)), "Favorit folgt der verschobenen Datei nicht.");
        await UndoAsync(); Check(favorites.Contains(first), "Favorit folgt dem Rückgängigmachen nicht.");
        GoBack(); Check(currentFolder == "Radio" && TypeFilter.SelectedIndex == 0, "Zurück verlässt die Favoriten nicht."); GoForward();
        Check(ViewTitle.Text == "Favoriten", "Vorwärts stellt die Favoriten nicht wieder her.");
        Navigate("Radio"); FileGrid.SelectedItem = Entry(first); ToggleFavorites(); Check(!Entry(first).IsFavorite, "Favorit lässt sich nicht entfernen.");
        var version = new FileVersion("synthetisch", DateTimeOffset.Now, "Synthetische Fassung", first);
        var versions = new VersionsWindow(first, [version], (_, _) => Task.FromResult(System.Text.Encoding.UTF8.GetBytes("Alter Stand")));
        await versions.ShowAsync(version); Check(versions.PreviewText == "Alter Stand" && versions.RestoreButton.IsEnabled, "Fassung wird nicht angezeigt.");
        CaptureFrame(versions, "Fassungen", 900, 560); versions.Close();
        var edited = await File.ReadAllBytesAsync(repository.Resolve(first));
        await RestoreVersionAsync(first, version, System.Text.Encoding.UTF8.GetBytes("Alter Stand"));
        var backup = Directory.GetFiles(repository.Resolve("Radio"), "*" + suffix + " (vorheriger Stand*").Single();
        Check(await File.ReadAllTextAsync(repository.Resolve(first)) == "Alter Stand" && (await File.ReadAllBytesAsync(backup)).SequenceEqual(edited), "Wiederherstellen verliert den ungesicherten Stand.");
        await UndoAsync(); Check((await File.ReadAllBytesAsync(repository.Resolve(first))).SequenceEqual(edited), "Wiederherstellen lässt sich nicht rückgängig machen.");
        File.Delete(backup);
        File.Delete(repository.Resolve(first)); File.Delete(repository.Resolve(second)); undo.Clear();
        await RefreshAndIndexAsync(); Navigate("");
    }
}
