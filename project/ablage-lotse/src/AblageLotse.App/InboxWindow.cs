using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using AblageLotse.Core;

namespace AblageLotse.App;

internal sealed class InboxRow(ArchiveEntry entry) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public ArchiveEntry Entry { get; } = entry;
    public string Name => Entry.Name;
    public string Content => Entry.ContentLabel;
    public string Target { get; private set; } = "";
    public string TargetLabel => Target.Length > 0 ? ArchiveBrowser.FriendlyPath(Target) : "Bleibt im Eingang";
    public bool Manual { get; private set; }
    public void Assign(string target, bool manual)
    {
        Target = target; Manual = manual;
        PropertyChanged?.Invoke(this, new(nameof(TargetLabel)));
    }
}

/// <summary>Sortiert den gesamten Eingang in einem Schritt ein. Vorschläge stammen nur aus gemerkten Zuordnungen.</summary>
internal sealed class InboxWindow : Window
{
    private readonly Func<ArchiveFile, string> textFor;
    private readonly RuleEngine rules = new();
    private readonly PreviewPane preview = new();
    private readonly TextBlock error = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    internal ComboBox Destination { get; } = new() { IsEditable = true, MinWidth = 230 };
    internal TextBox Keyword { get; } = new() { MinWidth = 150 };
    internal DataGrid EntriesGrid { get; }
    internal Button AcceptButton { get; }
    internal IReadOnlyList<InboxRow> Rows { get; }
    internal IReadOnlyList<SortRule>? ChangedRules { get; private set; }
    internal IReadOnlyList<(string Path, string Target)> Moves => Rows.Where(r => r.Target.Length > 0).Select(r => (r.Entry.RelativePath, r.Target)).ToArray();

    public InboxWindow(IEnumerable<ArchiveEntry> entries, IEnumerable<string> directories, IEnumerable<SortRule> savedRules, Func<ArchiveFile, string> textFor)
    {
        this.textFor = textFor; rules.Rules.AddRange(savedRules);
        Rows = entries.Select(e => new InboxRow(e)).ToArray();
        Style = (Style)Application.Current.FindResource(typeof(Window));
        Title = "Eingang einsortieren"; Width = Math.Min(1080, SystemParameters.WorkArea.Width); Height = Math.Min(680, SystemParameters.WorkArea.Height); MinWidth = 820; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new DockPanel { Margin = new Thickness(18) }; Content = root;

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);
        actions.Children.Add(new Button { Content = "Abbrechen", IsCancel = true });
        AcceptButton = new Button { Style = (Style)Application.Current.FindResource("PrimaryButton"), Margin = new Thickness(0) };
        AcceptButton.Click += (_, _) => DialogResult = true; actions.Children.Add(AcceptButton);

        var assign = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        var form = new StackPanel(); form.Children.Add(assign); form.Children.Add(error);
        error.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        DockPanel.SetDock(form, Dock.Bottom); root.Children.Add(form);
        void Label(string text) => assign.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        Label("Auswahl nach"); assign.Children.Add(Destination); Destination.Margin = new Thickness(0, 0, 14, 0);
        Label("künftig bei Begriff"); assign.Children.Add(Keyword); Keyword.Margin = new Thickness(0, 0, 14, 0); Keyword.ToolTip = "Optional: passende Dateien werden künftig automatisch dorthin gelegt";
        var apply = new Button { Content = "Zuweisen" }; apply.Click += (_, _) => Assign(); assign.Children.Add(apply);
        var keep = new Button { Content = "Im Eingang lassen", Margin = new Thickness(0) }; keep.Click += (_, _) => { foreach (InboxRow row in EntriesGrid!.SelectedItems) row.Assign("", true); Refresh(); }; assign.Children.Add(keep);
        Destination.ItemsSource = directories.Where(d => d != "Eingang" && !d.StartsWith("Eingang/", StringComparison.OrdinalIgnoreCase)).Append("Archiv").Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(d => d, StringComparer.CurrentCultureIgnoreCase).ToArray();
        AutomationProperties.SetName(Destination, "Zielordner"); AutomationProperties.SetName(Keyword, "Merkbegriff");

        preview.Width = 300; preview.Margin = new Thickness(14, 0, 0, 0); DockPanel.SetDock(preview, Dock.Right); root.Children.Add(preview);
        EntriesGrid = new DataGrid { ItemsSource = Rows, SelectionMode = DataGridSelectionMode.Extended, RowHeight = 38 };
        EntriesGrid.Columns.Add(new DataGridTextColumn { Header = "Datei oder Ordner", Binding = new Binding(nameof(InboxRow.Name)), MinWidth = 200, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        EntriesGrid.Columns.Add(new DataGridTextColumn { Header = "Größe", Binding = new Binding(nameof(InboxRow.Content)), Width = 90 });
        EntriesGrid.Columns.Add(new DataGridTextColumn { Header = "Ziel", Binding = new Binding(nameof(InboxRow.TargetLabel)), MinWidth = 200, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        AutomationProperties.SetName(EntriesGrid, "Einträge im Eingang"); root.Children.Add(EntriesGrid);
        EntriesGrid.SelectionChanged += async (_, _) =>
        {
            if (EntriesGrid.SelectedItem is InboxRow { Entry.File: { } file }) await preview.LoadAsync(file.FullPath, file.Size, TimeSpan.FromMilliseconds(150));
            else preview.Clear();
        };
        Closed += (_, _) => preview.Dispose();
        Suggest(); Refresh();
        Loaded += (_, _) => { EntriesGrid.SelectedIndex = Rows.Count > 0 ? 0 : -1; EntriesGrid.Focus(); };
    }

    internal void Assign()
    {
        error.Text = "";
        var selection = EntriesGrid.SelectedItems.Cast<InboxRow>().ToArray();
        if (selection.Length == 0) { error.Text = "Bitte zuerst einen Eintrag auswählen."; return; }
        try
        {
            var target = ArchiveBrowser.ValidateFolder(Destination.Text.Trim());
            RuleEngine.ValidateFolder(target);
            if (target.Length == 0 || target.Split('/')[0].Equals("Eingang", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Bitte einen Zielordner außerhalb des Eingangs wählen.");
            if (Keyword.Text.Trim().Length > 0) { rules.Remember(Keyword.Text.Trim(), target); ChangedRules = rules.Rules.ToArray(); Keyword.Text = ""; }
            foreach (var row in selection) row.Assign(target, true);
            Suggest(); Refresh();
        }
        catch (InvalidDataException ex) { error.Text = ex.Message; }
    }

    /// <summary>Eigene Zuweisungen bleiben bestehen; nur noch offene Einträge erhalten einen Vorschlag.</summary>
    private void Suggest()
    {
        foreach (var row in Rows.Where(r => !r.Manual))
        {
            var decision = rules.Decide(row.Name, row.Entry.File is { } file ? textFor(file) : "");
            row.Assign(decision.NeedsReview || decision.Area == "Eingang" ? "" : decision.RelativeFolder.TrimEnd('/'), false);
        }
    }

    private void Refresh()
    {
        var count = Moves.Count;
        AcceptButton.IsEnabled = count > 0;
        AcceptButton.Content = count == 1 ? "1 Eintrag einsortieren" : $"{count} Einträge einsortieren";
    }
}
