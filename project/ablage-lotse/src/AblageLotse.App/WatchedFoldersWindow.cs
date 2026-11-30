using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;
using AblageLotse.Core;

namespace AblageLotse.App;

/// <summary>Überwachte Ordner verwalten und neue Dateien bewusst übernehmen oder ausblenden.</summary>
internal sealed class WatchedFoldersWindow : Window
{
    private readonly WatchedFolders watched;
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly ListBox folders = new() { MaxHeight = 130, MinHeight = 60 };
    internal DataGrid Files { get; }
    internal Button ImportButton { get; }
    internal Button HideButton { get; }
    internal IReadOnlyList<WatchedFile> Selected { get; private set; } = [];

    public WatchedFoldersWindow(WatchedFolders watched, IReadOnlyList<WatchedFile> files)
    {
        this.watched = watched;
        Style = (Style)Application.Current.FindResource(typeof(Window));
        Title = "Überwachte Ordner"; Width = Math.Min(820, SystemParameters.WorkArea.Width); Height = Math.Min(620, SystemParameters.WorkArea.Height); MinWidth = 600; MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new DockPanel { Margin = new Thickness(18) }; Content = root;

        var top = new DockPanel(); DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        var manage = new StackPanel { Margin = new Thickness(14, 0, 0, 0) }; DockPanel.SetDock(manage, Dock.Right); top.Children.Add(manage);
        var add = new Button { Content = "Ordner hinzufügen …", Margin = new Thickness(0, 0, 0, 8) }; add.Click += (_, _) => AddFolder(); manage.Children.Add(add);
        var remove = new Button { Content = "Nicht mehr überwachen", Margin = new Thickness(0) }; remove.Click += (_, _) => RemoveFolder(); manage.Children.Add(remove);
        AutomationProperties.SetName(folders, "Überwachte Ordner"); top.Children.Add(folders);

        status.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); DockPanel.SetDock(status, Dock.Top); root.Children.Add(status);
        var heading = new TextBlock { Text = "Neue Dateien", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 8) };
        DockPanel.SetDock(heading, Dock.Top); root.Children.Add(heading);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);
        actions.Children.Add(new Button { Content = "Schließen", IsCancel = true });
        HideButton = new Button { Content = "Auswahl ausblenden", ToolTip = "Diese Dateien nicht mehr anbieten" }; HideButton.Click += (_, _) => HideSelection();
        ImportButton = new Button { Style = (Style)Application.Current.FindResource("PrimaryButton"), Margin = new Thickness(0), ToolTip = "Kopieren; die Originale bleiben am bisherigen Ort" };
        ImportButton.Click += (_, _) => { Selected = Chosen(); DialogResult = true; };
        actions.Children.Add(HideButton); actions.Children.Add(ImportButton);

        Files = new DataGrid { SelectionMode = DataGridSelectionMode.Extended, RowHeight = 38 };
        Files.Columns.Add(new DataGridTextColumn { Header = "Datei", Binding = new Binding(nameof(WatchedFile.Name)), MinWidth = 220, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        Files.Columns.Add(new DataGridTextColumn { Header = "Ordner", Binding = new Binding(nameof(WatchedFile.FolderName)), Width = 170 });
        Files.Columns.Add(new DataGridTextColumn { Header = "Größe", Binding = new Binding(nameof(WatchedFile.SizeLabel)), SortMemberPath = nameof(WatchedFile.Size), Width = 90 });
        AutomationProperties.SetName(Files, "Neue Dateien"); root.Children.Add(Files);
        Files.SelectionChanged += (_, _) => Refresh();
        ShowFolders(); ShowFiles(files);
    }

    private WatchedFile[] Chosen() => Files.SelectedItems.Cast<WatchedFile>().ToArray();
    private void ShowFolders()
    {
        folders.ItemsSource = watched.Folders;
        if (watched.Folders.Count == 0) status.Text = "Füge zum Beispiel deinen Download-Ordner hinzu. Neue Dateien werden dann hier angeboten; kopiert wird erst auf Klick.";
    }
    private void ShowFiles(IReadOnlyList<WatchedFile> files) { Files.ItemsSource = files; Files.SelectAll(); Refresh(); }
    private void Refresh()
    {
        var count = Files.SelectedItems.Count;
        ImportButton.IsEnabled = HideButton.IsEnabled = count > 0;
        ImportButton.Content = count == 1 ? "1 Datei übernehmen" : $"{count} Dateien übernehmen";
    }

    private void Try(Action action)
    {
        try { action(); status.Text = ""; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { status.Text = ex.Message; return; }
        ShowFolders();
    }
    private void AddFolder()
    {
        var picker = new OpenFolderDialog { Title = "Ordner überwachen", InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads") };
        if (picker.ShowDialog(this) == true) Try(() => watched.Add(picker.FolderName));
    }
    private void RemoveFolder()
    {
        if (folders.SelectedItem is not string folder) { status.Text = "Bitte zuerst einen Ordner auswählen."; return; }
        Try(() => { watched.Remove(folder); ShowFiles(Files.Items.Cast<WatchedFile>().Where(f => f.Folder != folder).ToArray()); });
    }
    private void HideSelection()
    {
        var chosen = Chosen();
        Try(() => { watched.MarkHandled(chosen); ShowFiles(Files.Items.Cast<WatchedFile>().Except(chosen).ToArray()); });
    }
}
