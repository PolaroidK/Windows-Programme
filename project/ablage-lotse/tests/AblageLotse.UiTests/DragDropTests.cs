using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AblageLotse.App;
using AblageLotse.Core;

namespace AblageLotse.UiTests;

/// <summary>Routierte Drag-and-drop-Ereignisse und Glasflächen.</summary>
internal sealed class DragDropTests(MainWindow window) : MainWindowDriver(window)
{
    public async Task RunAsync()
    {
        if (repository == null) throw new InvalidOperationException("Kein Testarchiv verbunden.");
        void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var sourceFolder = await repository.CreateFolderAsync("Knuddels/Radio", "Dragquelle " + suffix);
        var targetFolder = await repository.CreateFolderAsync("Knuddels/Radio", "Dragziel " + suffix);
        var sourceFile = "Knuddels/Radio/Grüße " + suffix + ".bin";
        await File.WriteAllBytesAsync(repository.Resolve(sourceFile), [1, 2, 3]);
        await File.WriteAllBytesAsync(repository.Resolve(sourceFolder + "/Original.bin"), [4, 5, 6]);
        await RefreshAndIndexAsync(); Navigate("Knuddels/Radio"); Rendering.Prepare(main, 1360, 900);
        var targetEntry = FileGrid.Items.Cast<ArchiveEntry>().Single(e => e.RelativePath == targetFolder);
        FileGrid.ScrollIntoView(targetEntry); FileGrid.UpdateLayout();
        var targetRow = (DataGridRow)FileGrid.ItemContainerGenerator.ContainerFromItem(targetEntry);
        activeDrag = new([sourceFile, sourceFolder]);
        var data = new DataObject(); data.SetData(EntryDragDrop.Format, activeDrag);
        // WPF erzeugt diese Argumente intern. Nur die isolierte Prüfung materialisiert sie ohne OLE-Desktopinteraktion.
        var constructor = typeof(DragEventArgs).GetConstructor(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null,
            [typeof(IDataObject), typeof(DragDropKeyStates), typeof(DragDropEffects), typeof(DependencyObject), typeof(Point)], null)
            ?? throw new InvalidOperationException("WPF-Drag-Ereignisse können nicht für die isolierte Prüfung erzeugt werden.");
        DragEventArgs Event(RoutedEvent type, DependencyObject target, IDataObject payload)
        {
            var args = (DragEventArgs)constructor.Invoke([payload, DragDropKeyStates.LeftMouseButton, DragDropEffects.Copy | DragDropEffects.Move, target, new Point(1, 1)]);
            args.RoutedEvent = type; return args;
        }
        var over = Event(DragDrop.DragOverEvent, targetRow, data); targetRow.RaiseEvent(over);
        Check(over.Handled && over.Effects == DragDropEffects.Move && GetIsDropTarget(targetRow), "Internes Ziehen hebt den Zielordner nicht hervor.");
        var fileEntry = FileGrid.Items.Cast<ArchiveEntry>().Single(e => e.RelativePath == sourceFile);
        FileGrid.ScrollIntoView(fileEntry); FileGrid.UpdateLayout();
        var fileRow = (DataGridRow)FileGrid.ItemContainerGenerator.ContainerFromItem(fileEntry);
        var invalid = Event(DragDrop.DragOverEvent, fileRow, data); fileRow.RaiseEvent(invalid);
        Check(invalid.Effects == DragDropEffects.None && !GetIsDropTarget(targetRow), "Eine Datei wird als Zielordner akzeptiert.");
        var external = new DataObject(DataFormats.FileDrop, new[] { Path.Combine(settingsStore.DirectoryPath, "Extern.txt") });
        var import = Event(DragDrop.DragOverEvent, FileGrid, external); FileGrid.RaiseEvent(import);
        Check(import.Effects == DragDropEffects.Copy, "Externer Dateiimport wurde durch internes Ziehen verändert.");
        var fake = new DataObject(); fake.SetData(EntryDragDrop.Format, new ArchiveDrag([sourceFile]));
        var rejected = Event(DragDrop.DragOverEvent, targetRow, fake); targetRow.RaiseEvent(rejected);
        Check(rejected.Effects == DragDropEffects.None, "Fremde interne Drag-Daten werden akzeptiert.");
        var drop = Event(DragDrop.DropEvent, targetRow, data); targetRow.RaiseEvent(drop);
        activeDrag = null;
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (Operations.IsRunning && DateTime.UtcNow < deadline) await Task.Delay(10);
        Check(!Operations.IsRunning && drop.Handled && drop.Effects == DragDropEffects.Move && dropHighlight == null, "Drop-Vorgang wurde nicht sauber abgeschlossen.");
        await RefreshAndIndexAsync();
        var movedFile = targetFolder + "/" + Path.GetFileName(sourceFile);
        var movedFolder = targetFolder + "/" + Path.GetFileName(sourceFolder);
        Check(File.ReadAllBytes(repository.Resolve(movedFile)).SequenceEqual(new byte[] { 1, 2, 3 }) && File.ReadAllBytes(repository.Resolve(movedFolder + "/Original.bin")).SequenceEqual(new byte[] { 4, 5, 6 }), "Routierter Drop verschiebt Dateien und Ordner nicht vollständig.");
        Check(!File.Exists(repository.Resolve(sourceFile)) && !Directory.Exists(Path.Combine(repository.Root, sourceFolder)), "Quellen wurden beim Drop kopiert statt verschoben.");
        Navigate(targetFolder); Rendering.Prepare(main, 1360, 900);
        var breadcrumb = Breadcrumbs.Children.OfType<Button>().Single(b => b.Tag is "Knuddels/Radio");
        Check(DropTarget(breadcrumb).Folder == "Knuddels/Radio", "Elternpfad fehlt als Drop-Ziel.");
        Check(DropTarget(AreaList.Items.Cast<ListBoxItem>().Single(i => i.Tag is "Radio")).Folder == "Radio", "Archivbereich fehlt als Drop-Ziel.");
        Directory.Delete(Path.Combine(repository.Root, targetFolder), true);
        await RefreshAndIndexAsync(); Navigate("Knuddels/Radio");
        Rendering.Prepare(main, 1360, 900); double shortHeight = ListSurface.ActualHeight;
        Navigate("Knuddels/Radio/Sendung"); Rendering.Prepare(main, 1360, 900);
        Check(ListSurface.ActualHeight > shortHeight && WorkSurface.ActualHeight <= WorkspaceSlot.ActualHeight + 1 && Descendants<ScrollViewer>(FileGrid).Any(s => s.ComputedVerticalScrollBarVisibility == Visibility.Visible), "Die Listenfläche wächst nicht mit dem Inhalt oder begrenzt lange Listen nicht auf die Fensterhöhe.");
        Navigate("");
        Rendering.Prepare(main, 1360, 900);
        Check(ArchiveBackground.Opacity == 1 && SearchPanel.Background is System.Windows.Media.SolidColorBrush { Color.A: > 0 and < 255 } && ListSurface.Background is System.Windows.Media.SolidColorBrush { Color.A: > 0 and < 255 } && WorkSurface.ActualHeight < WorkspaceSlot.ActualHeight - 100, $"Getrennte Glasflächen: Fläche {WorkSurface.ActualHeight}, Platz {WorkspaceSlot.ActualHeight}, Einträge {FileGrid.Items.Count}, Hintergrund {ArchiveBackground.Opacity}, Suche {SearchPanel.Background}, Liste {ListSurface.Background}.");
    }
}
