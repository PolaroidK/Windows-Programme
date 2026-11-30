using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using AblageLotse.Core;

namespace AblageLotse.App;

internal sealed class RestoreCollectionWindow : Window
{
    internal DataGrid Entries { get; }
    internal TextBox NameBox { get; } = new();
    internal Button RestoreButton { get; }
    internal Button CloseButton { get; }
    internal TextBlock Error { get; } = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    internal CheckBox UntrackedRules { get; } = new() { Visibility = Visibility.Collapsed, FontSize = 12, Margin = new Thickness(0, 10, 0, 0) };
    public bool IncludeUntracked => UntrackedRules.Visibility == Visibility.Visible && UntrackedRules.IsChecked == true;
    public WindowsRecycleBin.DeletedArea? SelectedArea => Entries.SelectedItem as WindowsRecycleBin.DeletedArea;
    public string TargetName => NameBox.Text;

    public RestoreCollectionWindow(ArchiveRepository repository, IReadOnlyList<WindowsRecycleBin.DeletedArea> entries, RuleEngine? rememberedRules = null)
    {
        Style = (Style)Application.Current.FindResource(typeof(Window));
        Title = "Gelöschte Ablagen wiederherstellen"; Width = 680; Height = 510; MinWidth = 580; MinHeight = 450;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new Grid { Margin = new Thickness(24) };
        root.RowDefinitions.Add(new() { Height = GridLength.Auto }); root.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new() { Height = GridLength.Auto }); root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        root.Children.Add(new TextBlock { Text = entries.Count == 0
            ? "Keine gelöschten Ablagen dieses Archivs im Windows-Papierkorb gefunden."
            : "Ablage auswählen und wiederherstellen. Ist der Name bereits vergeben, wähle einen anderen Namen.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16) });
        Entries = new DataGrid { ItemsSource = entries, SelectionMode = DataGridSelectionMode.Single, SelectionUnit = DataGridSelectionUnit.FullRow, AutoGenerateColumns = false, IsReadOnly = true, EnableColumnVirtualization = false };
        ScrollViewer.SetHorizontalScrollBarVisibility(Entries, ScrollBarVisibility.Disabled);
        System.Windows.Automation.AutomationProperties.SetName(Entries, "Gelöschte Ablagen dieses Archivs");
        var nameStyle = new Style(typeof(TextBlock));
        nameStyle.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        nameStyle.Setters.Add(new Setter(ToolTipProperty, new Binding("Name")));
        Entries.Columns.Add(new DataGridTextColumn { Header = "Ablage", Binding = new Binding("Name"), MinWidth = 180, ElementStyle = nameStyle, Width = 240 });
        Entries.Columns.Add(new DataGridTextColumn { Header = "Gelöscht am", Binding = new Binding("DeletedLabel"), SortMemberPath = "DeletedAt", Width = 195 });
        Entries.SizeChanged += (_, e) => Entries.Columns[0].Width = Math.Max(180, e.NewSize.Width - 195 - SystemParameters.VerticalScrollBarWidth - 2);
        Grid.SetRow(Entries, 1); root.Children.Add(Entries);
        var details = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
        details.Children.Add(new TextBlock { Text = "Wiederherstellen als", Margin = new Thickness(0, 0, 0, 5) });
        System.Windows.Automation.AutomationProperties.SetName(NameBox, "Name der wiederhergestellten Ablage");
        details.Children.Add(NameBox); Error.SetResourceReference(ForegroundProperty, "AccentBrush"); details.Children.Add(Error);
        details.Children.Add(new TextBlock { Text = "Beim Löschen pausierte Zuordnungen werden passend wieder aktiviert. Nur vorhandene Zielordner werden verwendet.", TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 10, 0, 0) });
        UntrackedRules.SetResourceReference(ForegroundProperty, "TextBrush");
        details.Children.Add(UntrackedRules);
        Grid.SetRow(details, 2); root.Children.Add(details);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        CloseButton = new Button { Content = "Schließen", IsDefault = true, IsCancel = true };
        CloseButton.Click += (_, _) => DialogResult = false;
        RestoreButton = new Button { Content = "Wiederherstellen", Style = (Style)Application.Current.FindResource("PrimaryButton") };
        RestoreButton.Click += (_, _) => { if (Validate()) DialogResult = true; };
        actions.Children.Add(CloseButton); actions.Children.Add(RestoreButton); Grid.SetRow(actions, 3); root.Children.Add(actions); Content = root;
        bool Validate()
        {
            try
            {
                NameBox.IsEnabled = SelectedArea != null;
                if (SelectedArea == null) { Error.Text = ""; return RestoreButton.IsEnabled = false; }
                ArchiveRepository.ValidateNewFolderName(TargetName);
                if (!ArchiveRepository.CanDeleteArea(TargetName)) throw new InvalidDataException("Bitte einen eigenen Ablagenamen wählen. Dieser Name ist geschützt.");
                var target = repository.Resolve(TargetName);
                if (File.Exists(target) || Directory.Exists(target)) throw new IOException("Dieser Name ist bereits vergeben. Bitte oben einen anderen Namen eingeben.");
                Error.Text = ""; return RestoreButton.IsEnabled = true;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { Error.Text = ex.Message; return RestoreButton.IsEnabled = false; }
        }
        NameBox.TextChanged += (_, _) => Validate();
        Entries.SelectionChanged += (_, _) => {
            NameBox.Text = SelectedArea?.Name ?? "";
            int count = SelectedArea == null ? 0 : rememberedRules?.UntrackedForRestoration(SelectedArea.Name) ?? 0;
            UntrackedRules.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            UntrackedRules.Content = count == 1 ? "Zusätzlich eine zuvor deaktivierte oder ältere Zuordnung aktivieren" : $"Zusätzlich {count} zuvor deaktivierte oder ältere Zuordnungen aktivieren";
            UntrackedRules.IsChecked = false; Validate();
        };
        Entries.SelectedIndex = entries.Count > 0 ? 0 : -1; Validate();
        Loaded += (_, _) => Entries.Focus();
    }
}
