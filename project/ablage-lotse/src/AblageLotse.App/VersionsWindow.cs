using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AblageLotse.Core;

namespace AblageLotse.App;

/// <summary>Zeigt gespeicherte Fassungen einer Datei. Die Vorschau entsteht im Arbeitsspeicher, ohne temporäre Dateien.</summary>
internal sealed class VersionsWindow : Window
{
    internal enum Choice { None, Restore, Copy }
    private readonly Func<FileVersion, CancellationToken, Task<byte[]>> read;
    private readonly bool sensitive;
    private readonly TextBlock info = new() { Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
    private readonly TextBox text = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas"), VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed };
    private readonly Image image = new() { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Visibility = Visibility.Collapsed };
    private CancellationTokenSource? loading;
    internal ListBox Versions { get; }
    internal Button RestoreButton { get; }
    internal Button CopyButton { get; }
    internal string PreviewText => text.Text;
    internal Choice Result { get; private set; }
    internal FileVersion? Selected { get; private set; }
    internal byte[]? SelectedContent { get; private set; }

    public VersionsWindow(string relativePath, IReadOnlyList<FileVersion> versions, Func<FileVersion, CancellationToken, Task<byte[]>> read)
    {
        this.read = read; sensitive = FileFormats.IsSensitive(relativePath);
        Style = (Style)Application.Current.FindResource(typeof(Window));
        Title = "Frühere Fassungen · " + Path.GetFileName(relativePath);
        Width = Math.Min(960, SystemParameters.WorkArea.Width); Height = Math.Min(660, SystemParameters.WorkArea.Height); MinWidth = 640; MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new DockPanel { Margin = new Thickness(18) }; Content = root;
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);
        actions.Children.Add(new Button { Content = "Schließen", IsCancel = true });
        CopyButton = new Button { Content = "Als Kopie speichern …", IsEnabled = false };
        RestoreButton = new Button { Content = "Wiederherstellen", IsEnabled = false, Style = (Style)Application.Current.FindResource("PrimaryButton"), Margin = new Thickness(0) };
        CopyButton.Click += (_, _) => { Result = Choice.Copy; DialogResult = true; };
        RestoreButton.Click += (_, _) => { Result = Choice.Restore; DialogResult = true; };
        actions.Children.Add(CopyButton); actions.Children.Add(RestoreButton);
        Versions = new ListBox { ItemsSource = versions, DisplayMemberPath = nameof(FileVersion.Label), Width = 190, Margin = new Thickness(0, 0, 14, 0) };
        System.Windows.Automation.AutomationProperties.SetName(Versions, "Gespeicherte Fassungen");
        DockPanel.SetDock(Versions, Dock.Left); root.Children.Add(Versions);
        info.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); DockPanel.SetDock(info, Dock.Top); root.Children.Add(info);
        var preview = new Grid(); preview.Children.Add(text); preview.Children.Add(image); root.Children.Add(preview);
        System.Windows.Automation.AutomationProperties.SetName(text, "Inhalt der Fassung");
        Versions.SelectionChanged += async (_, _) => await ShowAsync(Versions.SelectedItem as FileVersion);
        Loaded += (_, _) => { if (Versions.SelectedIndex < 0) Versions.SelectedIndex = versions.Count > 1 ? 1 : 0; };
        Closed += (_, _) => loading?.Cancel();
        if (versions.Count == 0) info.Text = "Von dieser Datei gibt es noch keine gespeicherte Fassung. Fassungen entstehen beim Abgleichen.";
    }

    internal async Task ShowAsync(FileVersion? version)
    {
        loading?.Cancel();
        var current = loading = new CancellationTokenSource(); var token = current.Token;
        RestoreButton.IsEnabled = CopyButton.IsEnabled = false; Selected = null; SelectedContent = null;
        text.Visibility = image.Visibility = Visibility.Collapsed; text.Text = ""; image.Source = null;
        if (version == null) return;
        info.Text = "Fassung wird geladen …";
        try
        {
            var bytes = await read(version, token);
            if (token.IsCancellationRequested) return;
            Selected = version; SelectedContent = bytes; RestoreButton.IsEnabled = CopyButton.IsEnabled = true;
            info.Text = version.Subject + " · " + ArchiveBrowser.FriendlyPath(version.Path);
            if (sensitive) { info.Text = "Geschützter Inhalt ohne Vorschau."; return; }
            if (FileFormats.Images.Contains(Path.GetExtension(version.Path)) && bytes.Length <= 32 * 1024 * 1024)
            {
                using var stream = new MemoryStream(bytes);
                var picture = new BitmapImage(); picture.BeginInit(); picture.CacheOption = BitmapCacheOption.OnLoad; picture.DecodePixelWidth = 1200; picture.StreamSource = stream; picture.EndInit(); picture.Freeze();
                image.Source = picture; image.Visibility = Visibility.Visible;
            }
            else if (TextDocument.CanEdit(version.Path, bytes.Length)) { text.Text = TextDocument.Parse(bytes).Text; text.Visibility = Visibility.Visible; }
            else info.Text += "\nKeine Vorschau für diesen Dateityp.";
        }
        catch (OperationCanceledException) { if (!token.IsCancellationRequested) info.Text = "Die Fassung konnte nicht rechtzeitig geladen werden."; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        { if (!token.IsCancellationRequested) info.Text = SelectedContent != null ? "Keine Vorschau möglich." : "Diese Fassung konnte nicht geladen werden."; }
    }
}
