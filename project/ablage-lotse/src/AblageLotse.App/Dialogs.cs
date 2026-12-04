using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using AblageLotse.Core;

namespace AblageLotse.App;

internal sealed class NewFolderWindow : Window
{
    private readonly ComboBox? parent;
    private readonly TextBox name = new() { Text = "Neuer Ordner" };
    public string ParentFolder => parent == null ? "" : ((FolderChoice)parent.SelectedItem).Path;
    public string FolderName => name.Text;
    internal CheckBox Subfolders { get; } = new() { Content = "Unterordner „Bilder“ und „Prompts“ mit anlegen", IsChecked = false, Margin = new Thickness(0, 12, 0, 0) };
    public bool WithSubfolders => Subfolders.IsChecked == true;

    public NewFolderWindow(IEnumerable<string> directories, string initialParent, bool newCollection = false)
    {
        Style = (Style)System.Windows.Application.Current.FindResource(typeof(Window));
        Title = newCollection ? "Neue Ablage erstellen" : "Neuer Ordner"; Width = 540; SizeToContent = SizeToContent.Height;
        if (newCollection) name.Text = "Neue Ablage";
        ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        if (!newCollection)
        {
            var choices = new[] { "", "Eingang", "Archiv" }.Concat(directories).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(p => new FolderChoice(p)).OrderBy(p => p.Path, StringComparer.CurrentCultureIgnoreCase).ToArray();
            parent = new ComboBox { ItemsSource = choices, DisplayMemberPath = "Label", Margin = new Thickness(0, 0, 0, 14) };
            parent.SelectedItem = choices.FirstOrDefault(p => p.Path.Equals(initialParent, StringComparison.OrdinalIgnoreCase)) ?? choices[0];
            System.Windows.Automation.AutomationProperties.SetName(parent, "Zielordner");
        }
        System.Windows.Automation.AutomationProperties.SetName(name, "Ordnername");
        var panel = new StackPanel { Margin = new Thickness(22) };
        if (parent != null) { panel.Children.Add(new TextBlock { Text = "Anlegen in", Margin = new Thickness(0, 0, 0, 5) }); panel.Children.Add(parent); }
        panel.Children.Add(new TextBlock { Text = newCollection ? "Name der Ablage" : "Ordnername", Margin = new Thickness(0, 0, 0, 5) }); panel.Children.Add(name);
        panel.Children.Add(Subfolders);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        error.SetResourceReference(ForegroundProperty, "AccentBrush"); panel.Children.Add(error);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        actions.Children.Add(new Button { Content = "Abbrechen", IsCancel = true });
        var create = new Button { Content = "Anlegen", IsDefault = true };
        create.SetResourceReference(StyleProperty, "PrimaryButton");
        create.Click += (_, _) =>
        {
            try
            {
                ArchiveRepository.ValidateNewFolderName(FolderName);
                if (newCollection && !ArchiveAreas.IsArea(FolderName)) throw new InvalidDataException("Dieser Name ist für die Programmverwaltung reserviert. Bitte einen anderen Namen wählen.");
                DialogResult = true;
            }
            catch (InvalidDataException ex) { error.Text = ex.Message; name.Focus(); }
        };
        actions.Children.Add(create); panel.Children.Add(actions); Content = panel;
        Loaded += (_, _) => { name.Focus(); name.SelectAll(); };
    }

    private sealed record FolderChoice(string Path)
    {
        public string Label => Path.Length == 0 ? "Meine Ablage (neues Thema)" : ArchiveBrowser.FriendlyPath(Path);
    }
}

internal static class TextPrompt
{
    public static string? Ask(Window owner, string title, string description, string initial)
    {
        var window = new Window { Owner = owner, Title = title, Width = 500, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize };
        var panel = new StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        var input = new TextBox { Text = initial, Margin = new Thickness(0, 0, 0, 16) }; panel.Children.Add(input);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true };
        var accept = new Button { Content = "Übernehmen", IsDefault = true }; accept.Click += (_, _) => window.DialogResult = true;
        buttons.Children.Add(cancel); buttons.Children.Add(accept); panel.Children.Add(buttons); window.Content = panel;
        window.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        return window.ShowDialog() == true && !string.IsNullOrWhiteSpace(input.Text) ? input.Text.Trim() : null;
    }
}

internal sealed class ReportWindow : Window
{
    public static void Show(Window owner, IReadOnlyList<ImportResult> report)
    {
        var window = new ReportWindow { Owner = owner, Title = "Übernahmebericht", Width = 950, Height = 520, Style = (Style)System.Windows.Application.Current.FindResource(typeof(Window)), WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var panel = new DockPanel { Margin = new Thickness(20) };
        var close = new Button { Content = "Schließen", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0), IsCancel = true }; close.Click += (_, _) => window.Close(); DockPanel.SetDock(close, Dock.Bottom); panel.Children.Add(close);
        var heading = new TextBlock { Text = $"{report.Count(r => r.Success && !r.Duplicate)} neu · {report.Count(r => r.Duplicate)} bereits vorhanden · {report.Count(r => !r.Success)} offen", FontSize = 18, Margin = new Thickness(0, 0, 0, 14) }; DockPanel.SetDock(heading, Dock.Top); panel.Children.Add(heading);
        var grid = new DataGrid { ItemsSource = report.Select(r => new { Datei = Path.GetFileName(r.Source), Ziel = r.Destination, Ergebnis = r.Message }), CanUserResizeColumns = true };
        foreach (var name in new[] { "Datei", "Ziel", "Ergebnis" }) grid.Columns.Add(new DataGridTextColumn { Header = name, Binding = new Binding(name), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        panel.Children.Add(grid); window.Content = panel; window.ShowDialog();
    }
}

internal sealed class RulesWindow : Window
{
    private readonly ObservableCollection<SortRule> items;
    private readonly ListBox list;
    private readonly TextBox name = new(), match = new();
    private readonly ComboBox destination = new() { IsEditable = true };
    private readonly CheckBox enabled = new() { Content = "Zuordnung aktiv", IsChecked = true, Margin = new Thickness(0, 10, 0, 10) };
    public IReadOnlyList<SortRule> SavedRules => items.ToArray();
    public bool InspectExisting { get; private set; }

    public RulesWindow(IEnumerable<SortRule> rules, IEnumerable<string> directories)
    {
        Style = (Style)System.Windows.Application.Current.FindResource(typeof(Window));
        Title = "Gemerkte Zuordnungen · AblageLotse"; Width = 830; Height = 640; MinWidth = 700; MinHeight = 570; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        items = new(rules);
        destination.ItemsSource = new[] { "Eingang", "Archiv" }.Concat(directories).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(d => d, StringComparer.CurrentCultureIgnoreCase).ToArray();
        destination.Text = "Eingang";
        var root = new DockPanel { Margin = new Thickness(22) };
        var description = new TextBlock { Text = "Begriff in Name oder Inhalt → Zielordner. Mehrdeutige Treffer bleiben im Eingang.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 18) }; DockPanel.SetDock(description, Dock.Top); root.Children.Add(description);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) }; DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);
        var cancel = new Button { Content = "Abbrechen", IsCancel = true }; actions.Children.Add(cancel);
        var inspect = new Button { Content = "Speichern und Vorschläge prüfen" }; inspect.Click += (_, _) => { InspectExisting = true; DialogResult = true; }; actions.Children.Add(inspect);
        var save = new Button { Content = "Speichern" }; save.Click += (_, _) => DialogResult = true; actions.Children.Add(save);
        var layout = new Grid(); layout.ColumnDefinitions.Add(new ColumnDefinition()); layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) }); root.Children.Add(layout);
        list = new ListBox { ItemsSource = items, DisplayMemberPath = "Name", Margin = new Thickness(0, 0, 18, 0) }; list.SelectionChanged += (_, _) => LoadSelection(); layout.Children.Add(list);
        var form = new StackPanel(); Grid.SetColumn(form, 1); layout.Children.Add(form);
        AddField(form, "Bezeichnung", name); AddField(form, "Merkbegriff", match); AddField(form, "Zielordner", destination); form.Children.Add(enabled);
        var buttons = new WrapPanel(); form.Children.Add(buttons);
        var add = new Button { Content = "Neu merken" }; add.Click += (_, _) => Apply(false); buttons.Children.Add(add);
        var update = new Button { Content = "Ändern" }; update.Click += (_, _) => Apply(true); buttons.Children.Add(update);
        var remove = new Button { Content = "Entfernen", Margin = new Thickness(0, 12, 8, 0) }; remove.Click += (_, _) => { if (list.SelectedItem is SortRule rule) items.Remove(rule); }; buttons.Children.Add(remove);
        var clear = new Button { Content = "Neue Eingabe", Margin = new Thickness(0, 12, 8, 0) }; clear.Click += (_, _) => { list.UnselectAll(); name.Text = match.Text = ""; destination.Text = "Eingang"; }; buttons.Children.Add(clear);
        Content = root;
    }
    private static void AddField(Panel panel, string label, Control control) { panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 6, 0, 4) }); control.Margin = new Thickness(0, 0, 0, 8); panel.Children.Add(control); }
    private void LoadSelection()
    {
        if (list.SelectedItem is not SortRule rule) return;
        name.Text = rule.Name; match.Text = rule.Match; destination.Text = rule.Area + (rule.Folder.Length > 0 ? "/" + rule.Folder : ""); enabled.IsChecked = rule.Enabled;
    }
    private void Apply(bool update)
    {
        try
        {
            var current = update ? list.SelectedItem as SortRule : null;
            if (update && current == null) return;
            var rule = new SortRule { Id = current?.Id ?? Guid.NewGuid(), Name = name.Text.Trim(), Match = match.Text.Trim(), Area = destination.Text.Replace('\\', '/').Split('/')[0], Folder = string.Join('/', destination.Text.Replace('\\', '/').Split('/').Skip(1)), Enabled = enabled.IsChecked == true };
            RuleEngine.Validate(rule);
            if (current == null) items.Add(rule); else items[items.IndexOf(current)] = rule;
            list.SelectedItem = rule;
        }
        catch (Exception ex) { AppMessage.Show(this, ex.Message, "Regel prüfen"); }
    }
}

internal sealed record MoveProposal(ArchiveFile File, SortDecision Decision)
{
    public string Name => File.Name;
    public string Previous => File.RelativePath;
    public string Target => Decision.RelativeFolder + "/" + ArchiveAreas.SafeName(File.Name);
}

internal sealed class ProposalsWindow : Window
{
    private readonly DataGrid grid;
    public MoveProposal[] Accepted => grid.SelectedItems.Cast<MoveProposal>().ToArray();
    public ProposalsWindow(MoveProposal[] proposals)
    {
        Style = (Style)System.Windows.Application.Current.FindResource(typeof(Window));
        Title = "Verschiebevorschläge prüfen"; Width = 1000; Height = 550; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new DockPanel { Margin = new Thickness(20) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) }; DockPanel.SetDock(actions, Dock.Bottom); panel.Children.Add(actions);
        var cancel = new Button { Content = "Abbrechen", IsCancel = true }; actions.Children.Add(cancel);
        var accept = new Button { Content = "Ausgewählte Vorschläge übernehmen" }; accept.Click += (_, _) => DialogResult = true; actions.Children.Add(accept);
        grid = new DataGrid { ItemsSource = proposals, SelectionMode = DataGridSelectionMode.Extended };
        foreach (var pair in new[] { ("Datei", "Name"), ("Bisher", "Previous"), ("Vorgeschlagenes Ziel", "Target") }) grid.Columns.Add(new DataGridTextColumn { Header = pair.Item1, Binding = new Binding(pair.Item2), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        panel.Children.Add(grid); Content = panel;
    }
}
