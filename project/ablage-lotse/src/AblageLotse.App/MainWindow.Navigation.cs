using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AblageLotse.Core;

namespace AblageLotse.App;

/// <summary>Themenleiste, Pfad, Verlauf und Suche.</summary>
public partial class MainWindow
{
    private bool navigating, searchSession;
    private int viewRevision;
    internal string CurrentFolder { get; private set; } = "";

    private ViewState CaptureView() => new(CurrentFolder, SearchBox.Text, SearchHere.IsChecked == true, (FileGrid.SelectedItem as ArchiveEntry)?.RelativePath,
        VisualTree.Descendants<ScrollViewer>(FileGrid).FirstOrDefault()?.VerticalOffset ?? 0, TypeFilter.SelectedIndex);

    internal void Navigate(string folder)
    {
        if (Operations.IsRunning) return;
        folder = ArchiveBrowser.ValidateFolder(folder);
        if (folder != CurrentFolder || SearchBox.Text.Length > 0 || TypeFilter.SelectedIndex > 0) History.Leave(CaptureView());
        ShowView(new(folder, "", false, null, 0));
    }
    private void ShowFavorites()
    {
        if (Operations.IsRunning) return;
        History.Leave(CaptureView());
        ShowView(new("", "", false, null, 0, (int)ArchiveFilter.Favorites));
    }
    internal void GoBack() { if (!Operations.IsRunning && History.Back(CaptureView()) is { } state) ShowView(state); }
    internal void GoForward() { if (!Operations.IsRunning && History.Forward(CaptureView()) is { } state) ShowView(state); }
    internal void GoUp() => Navigate(ArchiveBrowser.Parent(CurrentFolder));

    private void ShowView(ViewState state)
    {
        CurrentFolder = ArchiveBrowser.ValidateFolder(state.Folder); CloseDetails();
        if (Session is { } session)
            while (CurrentFolder.Length > 0 && !Directory.Exists(session.Repository.Resolve(CurrentFolder))) CurrentFolder = ArchiveBrowser.Parent(CurrentFolder);
        navigating = true;
        SearchBox.Text = state.Query; SearchHere.IsChecked = state.Here; TypeFilter.SelectedIndex = state.Filter; searchSession = state.Query.Length > 0;
        SelectSidebar();
        navigating = false; FilterFiles();
        FileGrid.SelectedItem = FileGrid.Items.Cast<ArchiveEntry>().FirstOrDefault(e => e.RelativePath == state.Selection);
        FileGrid.UpdateLayout(); RestoreScroll(state.Scroll);
        UpdateNavigationButtons();
    }

    private void RestoreScroll(double offset)
    {
        int revision = ++viewRevision;
        // Erst nach Zeilengenerierung und automatischer Selektionsanzeige scrollen.
        Dispatcher.BeginInvoke(() =>
        {
            if (disposed || revision != viewRevision) return;
            var scroll = VisualTree.Descendants<ScrollViewer>(FileGrid).FirstOrDefault();
            scroll?.ScrollToVerticalOffset(offset); scroll?.UpdateLayout();
        }, DispatcherPriority.Loaded);
    }

    private void RefreshSidebar()
    {
        navigating = true;
        while (AreaList.Items.Count > 3) AreaList.Items.RemoveAt(AreaList.Items.Count - 1);
        foreach (var area in ArchiveAreas.SidebarOrder(Session!.Areas))
            AreaList.Items.Add(area.Equals(ArchiveAreas.Access, StringComparison.OrdinalIgnoreCase)
                ? new ListBoxItem { Content = area, Tag = area, ToolTip = "Zugangsdaten: öffnen nur extern, ohne Vorschau und ohne Inhaltssuche." }
                : new ListBoxItem { Content = area, Tag = area });
        SelectSidebar();
        navigating = false;
    }

    private void SelectSidebar()
    {
        bool previous = navigating; navigating = true;
        AreaList.SelectedItem = TypeFilter.SelectedIndex == (int)ArchiveFilter.Favorites ? FavoritesItem
            : AreaList.Items.Cast<ListBoxItem>().FirstOrDefault(i => (string)i.Tag == CurrentFolder.Split('/')[0]);
        navigating = previous;
    }

    private void BuildBreadcrumbs()
    {
        UpdateNavigationButtons();
        Breadcrumbs.Children.Clear(); UpButton.Tag = ArchiveBrowser.Parent(CurrentFolder);
        void Add(string label, string path)
        {
            if (Breadcrumbs.Children.Count > 0) Breadcrumbs.Children.Add(new TextBlock { Text = "›", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) });
            var button = new Button { Content = new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 140 }, ToolTip = ArchiveBrowser.FriendlyPath(path), Padding = new Thickness(5, 3, 5, 3), MinHeight = 28, Margin = new Thickness(0, 0, 4, 0), BorderThickness = new Thickness(0), Background = Brushes.Transparent };
            button.Tag = path; button.Click += (_, _) => Navigate(path); Breadcrumbs.Children.Add(button);
        }
        Add("Meine Themen", ""); string path = "";
        var parts = CurrentFolder.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            path = path.Length == 0 ? parts[i] : path + "/" + parts[i];
            if (parts.Length > 3 && i > 0 && i < parts.Length - 2) { if (i == parts.Length - 3) Add("…", path); continue; }
            Add(ArchiveBrowser.Label(path), path);
        }
    }

    private void UpdateNavigationButtons()
    {
        bool idle = !Operations.IsRunning;
        BackButton.IsEnabled = idle && History.CanGoBack; ForwardButton.IsEnabled = idle && History.CanGoForward; UpButton.IsEnabled = idle && CurrentFolder.Length > 0;
    }

    private void Back_Click(object sender, RoutedEventArgs e) => GoBack();
    private void Forward_Click(object sender, RoutedEventArgs e) => GoForward();
    private void Up_Click(object sender, RoutedEventArgs e) => GoUp();
    private void Area_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!ready || navigating || AreaList.SelectedItem is not ListBoxItem item) return;
        if (item == FavoritesItem) ShowFavorites(); else Navigate((string)item.Tag);
    }
    private void Search_Changed(object sender, TextChangedEventArgs e)
    {
        if (!ready || navigating) return;
        History.ClearForward();
        if (!searchSession && SearchBox.Text.Length > 0) { History.Leave(CaptureView() with { Query = "" }); searchSession = true; }
        if (SearchBox.Text.Length == 0) searchSession = false;
        FilterFiles(); UpdateNavigationButtons();
    }
    private void SearchScope_Changed(object sender, RoutedEventArgs e) { if (ready && !navigating) { History.ClearForward(); FilterFiles(); UpdateNavigationButtons(); } }

    private void HandleNavigationKeys(object sender, KeyEventArgs e)
    {
        if (Operations.IsRunning) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key; bool alt = Keyboard.Modifiers == ModifierKeys.Alt;
        if (key == Key.BrowserBack || key == Key.Left && alt) GoBack();
        else if (key == Key.BrowserForward || key == Key.Right && alt) GoForward();
        else if (key == Key.Up && alt) GoUp();
        else if (key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { SearchBox.Focus(); SearchBox.SelectAll(); }
        else if (key == Key.Escape && SearchBox.IsKeyboardFocusWithin) SearchBox.Clear();
        else return;
        e.Handled = true;
    }
    private void HandleNavigationMouse(object sender, MouseButtonEventArgs e)
    {
        if (Operations.IsRunning || e.ChangedButton is not MouseButton.XButton1 and not MouseButton.XButton2) return;
        if (e.ChangedButton == MouseButton.XButton1) GoBack(); else GoForward();
        e.Handled = true;
    }
}
