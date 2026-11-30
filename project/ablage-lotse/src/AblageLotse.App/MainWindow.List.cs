using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using AblageLotse.Core;

namespace AblageLotse.App;

/// <summary>Dateiliste und Detailbereich.</summary>
public partial class MainWindow
{
    private readonly DispatcherTimer detailsTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private ArchiveSort sort = ArchiveSort.None;
    private bool sortDescending, rebinding;
    private EntryQuery? shownQuery;
    internal PreviewPane DetailsPreview { get; } = new();
    internal ArchiveFile? Selected { get; private set; }

    private EntryQuery CurrentQuery => new(CurrentFolder, SearchBox.Text.Trim(), SearchHere.IsChecked == true, (ArchiveFilter)Math.Max(0, TypeFilter.SelectedIndex), sort, sortDescending);
    internal string[] SelectedPaths() => FileGrid.SelectedItems.Cast<ArchiveEntry>().Select(e => e.RelativePath).ToArray();

    internal void FilterFiles()
    {
        if (!ready) return;
        var query = CurrentQuery; var list = query.Run(Session);
        double scroll = query == shownQuery ? VisualTree.Descendants<ScrollViewer>(FileGrid).FirstOrDefault()?.VerticalOffset ?? 0 : 0;
        shownQuery = query;
        LocationColumn.Visibility = query.IsFlat ? Visibility.Visible : Visibility.Collapsed;
        ShowEntries(list.Entries, scroll);
        ViewTitle.Text = list.Title; FileCount.Text = list.CountLabel;
        bool idle = !Operations.IsRunning;
        SearchHere.IsEnabled = CurrentFolder.Length > 0 && idle;
        SortInboxButton.Visibility = CurrentFolder == "Eingang" && !query.IsFlat && list.Entries.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        NewFolderButton.Content = CurrentFolder.Length == 0 ? "Neue Ablage …" : "Neuer Ordner …";
        NewFolderButton.IsEnabled = RestoreCollectionsButton.IsEnabled = Session != null && idle;
        BuildBreadcrumbs();
        if (FileGrid.SelectedItem is ArchiveEntry { IsDirectory: false }) ShowSelection(); else CloseDetails();
        UpdateWorkspaceLayout();
    }

    /// <summary>Bindet nur bei geändertem Inhalt neu und erhält Mehrfachauswahl, Sortierung und Scrollposition.</summary>
    private void ShowEntries(IReadOnlyList<ArchiveEntry> entries, double scroll)
    {
        if (FileGrid.ItemsSource is IReadOnlyList<ArchiveEntry> shown && shown.SequenceEqual(entries)) return;
        var chosen = SelectedPaths().ToHashSet(StringComparer.OrdinalIgnoreCase);
        rebinding = true;
        FileGrid.ItemsSource = entries;
        foreach (var entry in entries.Where(e => chosen.Contains(e.RelativePath))) FileGrid.SelectedItems.Add(entry);
        rebinding = false;
        foreach (var column in FileGrid.Columns)
            column.SortDirection = sort == ArchiveSort.None || SortOf(column) != sort ? null : sortDescending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        RestoreScroll(scroll);
    }

    private ArchiveSort SortOf(DataGridColumn column) => column == LocationColumn ? ArchiveSort.Location : column == TypeColumn ? ArchiveSort.Type :
        column == SizeColumn ? ArchiveSort.Size : column == ModifiedColumn ? ArchiveSort.Modified : ArchiveSort.Name;

    private void FileGrid_Sorting(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        var next = SortOf(e.Column);
        SortBy(next, sort == next ? !sortDescending : next is ArchiveSort.Modified or ArchiveSort.Size);
    }
    internal void SortBy(ArchiveSort next, bool descending) { sort = next; sortDescending = descending; FilterFiles(); }

    private void TypeFilter_Changed(object sender, SelectionChangedEventArgs e) { if (ready && !navigating) { SelectSidebar(); FilterFiles(); } }

    private void File_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (rebinding || !ready) return;
        if (FileGrid.SelectedItem is ArchiveEntry { IsDirectory: false }) ShowSelection(); else CloseDetails();
    }

    private void ShowSelection()
    {
        if (FileGrid.SelectedItem is not ArchiveEntry { File: { } file }) return;
        UseTemplateButton.Visibility = FileGrid.SelectedItems.Count == 1 ? Visibility.Visible : Visibility.Collapsed;
        bool visible = DetailsPanel.Visibility == Visibility.Visible, same = Selected == file;
        Selected = file;
        if (visible && same) return;
        // Solange ein Doppelklick möglich ist, darf das Einblenden die Liste nicht unter der Maus verschieben.
        if (!visible && Mouse.LeftButton == MouseButtonState.Pressed) { detailsTimer.Stop(); detailsTimer.Start(); }
        else ShowDetails();
    }

    private async void ShowDetails()
    {
        if (Selected is not { } file) return;
        SelectedName.Text = file.Name; SelectedName.ToolTip = file.Name;
        SelectedPath.Text = ArchiveBrowser.FriendlyPath(ArchiveBrowser.Parent(file.RelativePath)); SelectedPath.ToolTip = SelectedPath.Text;
        OpenButton.Content = TextDocument.CanEdit(file.RelativePath, file.Size) ? "Bearbeiten" : "Öffnen";
        DetailColumn.Width = new GridLength(320); DetailsPanel.Visibility = Visibility.Visible; UpdateWorkspaceLayout();
        await DetailsPreview.LoadAsync(file.FullPath, file.Size, TimeSpan.FromMilliseconds(150));
    }

    internal void CloseDetails()
    {
        detailsTimer.Stop(); Selected = null; DetailsPreview.Clear();
        DetailsPanel.Visibility = Visibility.Collapsed; DetailColumn.Width = new GridLength(0); UpdateWorkspaceLayout();
    }
    private void CloseDetails_Click(object sender, RoutedEventArgs e) { FileGrid.UnselectAll(); CloseDetails(); }

    private void SelectEntry(string? path)
    {
        FileGrid.SelectedItem = FileGrid.Items.Cast<ArchiveEntry>().FirstOrDefault(e => e.RelativePath == path);
        if (FileGrid.SelectedItem != null) FileGrid.ScrollIntoView(FileGrid.SelectedItem);
    }

    private void ShowNewFiles()
    {
        var count = Session?.NewFiles.Count ?? 0;
        NewFilesButton.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        NewFilesButton.Content = count == 1 ? "1 neue Datei …" : $"{count} neue Dateien …";
    }

    private void FileGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        ModifiedColumn.Visibility = FileGrid.ActualWidth >= 650 ? Visibility.Visible : Visibility.Collapsed;
        TypeColumn.Visibility = FileGrid.ActualWidth >= 480 ? Visibility.Visible : Visibility.Collapsed;
    }
    private void Workspace_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateWorkspaceLayout();
    private void UpdateWorkspaceLayout()
    {
        if (!ready || WorkspaceSlot.ActualHeight <= 0) return;
        static double OuterHeight(FrameworkElement element) => element.ActualHeight + element.Margin.Top + element.Margin.Bottom;
        double available = WorkspaceSlot.ActualHeight - OuterHeight(SearchPanel) - OuterHeight(ImportPanel) - ListSurface.Padding.Top - ListSurface.Padding.Bottom - 2;
        double content = Math.Max(134, FileGrid.ColumnHeaderHeight + FileGrid.RowHeight * FileGrid.Items.Count + 10);
        // Die Vorschau nutzt die verfügbare Höhe; ohne Details endet die Liste nach ihrem Inhalt.
        bool details = DetailsPanel.Visibility == Visibility.Visible;
        FilePanel.Height = Math.Max(100, details ? available : Math.Min(content, available));
        DetailsPanel.Height = details ? FilePanel.Height : double.NaN;
    }
}
