using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AblageLotse.Core;

namespace AblageLotse.App;

internal sealed record ArchiveDrag(string[] Paths);

/// <summary>Internes Verschieben per Ziehen und externer Kopierimport durch Ablegen.</summary>
public sealed class EntryDragDrop
{
    internal const string Format = "AblageLotse.InternalArchiveEntries";
    public static readonly DependencyProperty IsDropTargetProperty = DependencyProperty.RegisterAttached("IsDropTarget", typeof(bool), typeof(EntryDragDrop), new PropertyMetadata(false));
    public static bool GetIsDropTarget(DependencyObject value) => (bool)value.GetValue(IsDropTargetProperty);
    public static void SetIsDropTarget(DependencyObject value, bool enabled) => value.SetValue(IsDropTargetProperty, enabled);

    private readonly DataGrid grid;
    private readonly Border surface;
    private readonly Func<bool> available;
    private readonly Func<string> currentFolder;
    private readonly Action<string> status;
    private readonly Func<string[], string, Task> move;
    private readonly Func<string[], Task> import;
    private readonly Action finished;
    private Point start;
    private ArchiveEntry? pressed;
    private bool deferredSelection;

    internal ArchiveDrag? Active { get; set; }
    internal DependencyObject? Highlighted { get; private set; }

    internal EntryDragDrop(Window window, DataGrid grid, Border surface, Func<bool> available, Func<string> currentFolder, Action<string> status,
        Func<string[], string, Task> move, Func<string[], Task> import, Action finished)
    {
        this.grid = grid; this.surface = surface; this.available = available; this.currentFolder = currentFolder; this.status = status;
        this.move = move; this.import = import; this.finished = finished;
        grid.PreviewMouseLeftButtonDown += Pressed; grid.PreviewMouseLeftButtonUp += Released; grid.PreviewMouseMove += Moved;
        window.DragOver += Over; window.DragLeave += (_, _) => Highlight(null); window.Drop += Dropped;
    }

    private void Pressed(object sender, MouseButtonEventArgs e)
    {
        pressed = null; deferredSelection = false;
        if (!available() || e.ClickCount != 1 || e.OriginalSource is not DependencyObject node || VisualTree.FindParent<DataGridRow>(node) is not { Item: ArchiveEntry entry } row) return;
        if (ArchiveAreas.IsArea(entry.RelativePath)) return;
        start = e.GetPosition(grid); pressed = entry;
        // Eine vorhandene Mehrfachauswahl bleibt bis zum Ziehen erhalten.
        if (row.IsSelected && grid.SelectedItems.Count > 1 && Keyboard.Modifiers == ModifierKeys.None) { deferredSelection = true; e.Handled = true; }
    }

    private void Released(object sender, MouseButtonEventArgs e)
    {
        if (deferredSelection && pressed != null) grid.SelectedItem = pressed;
        pressed = null; deferredSelection = false;
    }

    private void Moved(object sender, MouseEventArgs e)
    {
        if (pressed == null || Active != null || !available() || e.LeftButton != MouseButtonState.Pressed) return;
        var position = e.GetPosition(grid);
        if (Math.Abs(position.X - start.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(position.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var selection = grid.SelectedItems.Cast<ArchiveEntry>().ToArray();
        if (!selection.Contains(pressed)) selection = [pressed];
        pressed = null; deferredSelection = false;
        if (selection.Any(entry => ArchiveAreas.IsArea(entry.RelativePath))) return;
        Active = new(selection.Select(entry => entry.RelativePath).ToArray());
        try
        {
            var data = new DataObject(); data.SetData(Format, Active);
            if (DragDrop.DoDragDrop(grid, data, DragDropEffects.Move) == DragDropEffects.None && available()) status("Verschieben abgebrochen.");
        }
        finally { Active = null; Highlight(null); finished(); }
    }

    internal (string? Folder, DependencyObject? Element) Target(DependencyObject? node)
    {
        if (node == null) return (null, null);
        if (VisualTree.FindParent<DataGridRow>(node) is { Item: ArchiveEntry entry } row) return entry.IsDirectory ? (entry.RelativePath, row) : (null, null);
        // Nur echte Themen sind Ziele; der Favoriteneintrag ist kein Ordner.
        if (VisualTree.FindParent<ListBoxItem>(node) is { Tag: string area } item) return ArchiveAreas.IsArea(area) ? (area, item) : (null, null);
        if (VisualTree.FindParent<Button>(node) is { Tag: string { Length: > 0 } path } button) return (path, button);
        if (VisualTree.FindParent<DataGrid>(node) == grid && currentFolder().Length > 0) return (currentFolder(), grid);
        return (null, null);
    }

    private bool CanDrop(ArchiveDrag drag, string? folder)
    {
        if (folder == null || !available() || !ReferenceEquals(Active, drag)) return false;
        try { return ArchiveMoves.Plan(drag.Paths, folder).Length > 0; }
        catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentException) { return false; }
    }

    internal void Highlight(DependencyObject? element)
    {
        if (ReferenceEquals(Highlighted, element)) return;
        if (Highlighted != null) SetIsDropTarget(Highlighted, false);
        if (Highlighted == grid) surface.BorderBrush = Brushes.Transparent;
        Highlighted = element;
        if (element != null) SetIsDropTarget(element, true);
        if (element == grid) surface.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
    }

    private void Over(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (!e.Data.GetDataPresent(Format)) { e.Effects = AcceptsFiles(e) ? DragDropEffects.Copy : DragDropEffects.None; return; }
        var target = Target(e.OriginalSource as DependencyObject);
        bool accepted = (e.AllowedEffects & DragDropEffects.Move) != 0 && e.Data.GetData(Format) is ArchiveDrag drag && CanDrop(drag, target.Folder);
        e.Effects = accepted ? DragDropEffects.Move : DragDropEffects.None;
        Highlight(accepted ? target.Element : null);
        if (accepted) status("Verschieben nach „" + ArchiveBrowser.FriendlyPath(target.Folder!) + "“");
    }

    private async void Dropped(object sender, DragEventArgs e)
    {
        e.Handled = true; Highlight(null); e.Effects = DragDropEffects.None;
        if (e.Data.GetDataPresent(Format))
        {
            var target = Target(e.OriginalSource as DependencyObject);
            if ((e.AllowedEffects & DragDropEffects.Move) == 0 || e.Data.GetData(Format) is not ArchiveDrag drag || !CanDrop(drag, target.Folder)) return;
            e.Effects = DragDropEffects.Move; await move(drag.Paths, target.Folder!);
        }
        else if (AcceptsFiles(e) && e.Data.GetData(DataFormats.FileDrop) is string[] paths) { e.Effects = DragDropEffects.Copy; await import(paths); }
    }

    private bool AcceptsFiles(DragEventArgs e) => available() && (e.AllowedEffects & DragDropEffects.Copy) != 0 && e.Data.GetDataPresent(DataFormats.FileDrop);
}
