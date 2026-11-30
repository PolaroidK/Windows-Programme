using System.Windows;
using System.Windows.Controls;
using AblageLotse.Core;

namespace AblageLotse.App;

internal sealed class AssignmentWindow : Window
{
    private readonly ComboBox destination = new() { IsEditable = true };
    private readonly CheckBox remember = new() { Content = "Für ähnliche Dateien merken", Margin = new Thickness(0, 18, 0, 8) };
    private readonly TextBox keyword = new();
    public string Area => destination.Text.Replace('\\', '/').Split('/')[0];
    public string AreaLabel => Area;
    public string Folder => string.Join('/', destination.Text.Replace('\\', '/').Split('/').Skip(1));
    public bool Remember => remember.IsChecked == true;
    public string Keyword => keyword.Text.Trim();

    public AssignmentWindow(ArchiveFile file, IReadOnlyList<string> directories, int count)
    {
        Style = (Style)Application.Current.FindResource(typeof(Window));
        Title = "Zuordnen · AblageLotse"; Width = 560; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(24) }; Content = panel;
        panel.Children.Add(new TextBlock { Text = count == 1 ? file.Name : $"{count} Dateien", FontSize = 18, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 16) });
        panel.Children.Add(new TextBlock { Text = "Ablegen in", Margin = new Thickness(0, 0, 0, 5) });
        destination.ItemsSource = new[] { "Eingang", "Archiv" }.Concat(directories).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(d => d, StringComparer.CurrentCultureIgnoreCase).ToArray();
        destination.Text = ArchiveBrowser.Parent(file.RelativePath);
        System.Windows.Automation.AutomationProperties.SetName(destination, "Zielordner"); panel.Children.Add(destination);
        panel.Children.Add(remember); remember.SetResourceReference(Control.ForegroundProperty, "TextBrush");
        var learning = new StackPanel { Visibility = Visibility.Collapsed };
        learning.Children.Add(new TextBlock { Text = "Wenn Name oder Inhalt diesen Begriff enthält:", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 5) });
        keyword.Text = Path.GetFileNameWithoutExtension(file.Name); learning.Children.Add(keyword); panel.Children.Add(learning);
        System.Windows.Automation.AutomationProperties.SetName(keyword, "Merkbegriff");
        remember.Checked += (_, _) => learning.Visibility = Visibility.Visible; remember.Unchecked += (_, _) => learning.Visibility = Visibility.Collapsed;
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) }; error.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush"); panel.Children.Add(error);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) }; panel.Children.Add(actions);
        actions.Children.Add(new Button { Content = "Abbrechen", IsCancel = true });
        var accept = new Button { Content = "Verschieben", IsDefault = true, Style = (Style)Application.Current.FindResource("PrimaryButton") }; actions.Children.Add(accept);
        accept.Click += (_, _) => {
            try {
                ArchiveBrowser.ValidateFolder(destination.Text);
                RuleEngine.Validate(new() { Match = Remember ? Keyword : "Ziel", Area = Area, Folder = Folder }); DialogResult = true;
            } catch (Exception ex) { error.Text = ex.Message; }
        };
    }
}

internal sealed class PreviewWindow : Window, IDisposable
{
    private readonly string path;
    private readonly long size;
    private readonly PreviewPane pane = new();
    public string TextContent => pane.TextContent;
    public bool HasImage => pane.HasImage;

    public PreviewWindow(string name, string path, long size)
    {
        this.path = path; this.size = size;
        Style = (Style)Application.Current.FindResource(typeof(Window));
        Title = name + " · Vorschau"; Width = Math.Min(860, SystemParameters.WorkArea.Width); Height = Math.Min(700, SystemParameters.WorkArea.Height); MinWidth = 480; MinHeight = 350; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new DockPanel { Margin = new Thickness(22) }; Content = panel;
        var close = new Button { Content = "Schließen", IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) }; close.Click += (_, _) => Close(); DockPanel.SetDock(close, Dock.Bottom); panel.Children.Add(close);
        panel.Children.Add(pane);
        Loaded += async (_, _) => await LoadAsync(); Closed += (_, _) => Dispose();
    }
    public Task LoadAsync() => pane.LoadAsync(path, size);
    public void Dispose() => pane.Dispose();
}
