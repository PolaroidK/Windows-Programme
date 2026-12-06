using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AblageLotse.App;
using AblageLotse.Core;

namespace AblageLotse.UiTests;

/// <summary>Vorbereitung der Aufnahmen und Prüfung von Layout und Kontrast.</summary>
internal sealed class LayoutChecks(MainWindow window) : MainWindowDriver(window)
{
    public void ShowBusy(bool busy)
    {
        SetBusy(busy);
        if (busy)
        {
            var example = new GitState("main", 18, 1, 2, "Synthetischer Beispielstand");
            LocalGitLabel.Text = GitStatusText.Local(example); RemoteGitLabel.Text = GitStatusText.Remote(example);
            SetStatus("GitHub wird geprüft …");
        }
    }

    public void Show(string folder, string? selectedName)
    {
        main.SetStatus("Bereit."); OpenCopyButton.Visibility = Visibility.Collapsed;
        Navigate(folder);
        if (selectedName != null) FileGrid.SelectedItem = FileGrid.Items.Cast<ArchiveEntry>().First(e => e.Name == selectedName);
    }

    public void ShowDropTarget(string? name)
    {
        if (name == null) return;
        var entry = FileGrid.Items.Cast<ArchiveEntry>().Single(e => e.IsDirectory && e.Name == name);
        FileGrid.ScrollIntoView(entry); FileGrid.UpdateLayout();
        main.Drag.Highlight(FileGrid.ItemContainerGenerator.ContainerFromItem(entry));
        main.SetStatus("Verschieben nach „" + ArchiveBrowser.FriendlyPath(entry.RelativePath) + "“");
    }

    public void CheckLayout()
    {
        var state = RemoteGitLabel.TranslatePoint(new Point(), (UIElement)Content);
        if (state.Y + RemoteGitLabel.ActualHeight > ((FrameworkElement)Content).ActualHeight - 28)
            throw new InvalidOperationException("GitHub-Stand liegt außerhalb des sichtbaren Fensters.");
        if (FileGrid.ActualHeight < 100 || FileGrid.ActualWidth < 240) throw new InvalidOperationException("Dateiansicht ist zu klein.");
        if (WorkSurface.ActualHeight > WorkspaceSlot.ActualHeight + 1) throw new InvalidOperationException("Arbeitsfläche ragt aus dem verfügbaren Bereich.");
        if (FileGrid.Items.Count <= 5 && DetailsPanel.Visibility != Visibility.Visible && FilePanel.ActualHeight > 290) throw new InvalidOperationException("Kurze Dateiliste enthält eine übergroße Leerfläche.");
        foreach (var panel in new[] { ImportPanel, ListSurface })
        {
            var start = panel.TranslatePoint(new Point(), WorkspaceSlot);
            var reference = SearchPanel.TranslatePoint(new Point(), WorkspaceSlot);
            if (Math.Abs(start.X - reference.X) > 0.5 || Math.Abs(panel.ActualWidth - SearchPanel.ActualWidth) > 0.5)
                throw new InvalidOperationException("Getrennte Glasflächen haben unterschiedliche Außenkanten.");
        }
        foreach (var pair in new[] { (SyncButton, ChooseFolderButton) })
            if (Math.Abs(pair.Item1.TranslatePoint(new Point(), WorkspaceSlot).X - pair.Item2.TranslatePoint(new Point(), WorkspaceSlot).X) > 0.5 || Math.Abs(pair.Item1.ActualWidth - pair.Item2.ActualWidth) > 0.5)
                throw new InvalidOperationException("Aktionsschaltflächen stehen nicht genau untereinander.");
        CheckGlassContrast();
        foreach (var scroll in Descendants<ScrollViewer>(FileGrid))
        {
            if (scroll.ComputedHorizontalScrollBarVisibility == Visibility.Visible) throw new InvalidOperationException("Waagerechte Scrollleiste in der Dateiansicht.");
            if (FilePanel.Height >= FileGrid.ColumnHeaderHeight + FileGrid.RowHeight * FileGrid.Items.Count + 8 && scroll.ComputedVerticalScrollBarVisibility == Visibility.Visible)
                throw new InvalidOperationException("Unnötige Scrollleiste bei vollständig passender Dateiliste.");
        }
        if (DetailsPanel.Visibility == Visibility.Visible)
        {
            var last = Descendants<Button>(DetailsPanel).Last(b => b.Visibility == Visibility.Visible);
            if (last.TransformToAncestor(DetailsPanel).Transform(new Point(0, last.ActualHeight)).Y > DetailsPanel.ActualHeight - DetailsPanel.Padding.Bottom) throw new InvalidOperationException("Dateiaktionen abgeschnitten.");
        }
    }

    private void CheckGlassContrast()
    {
        static Color Over(Color tint, Color background)
        {
            double alpha = tint.A / 255d;
            return Color.FromRgb((byte)Math.Round(tint.R * alpha + background.R * (1 - alpha)), (byte)Math.Round(tint.G * alpha + background.G * (1 - alpha)), (byte)Math.Round(tint.B * alpha + background.B * (1 - alpha)));
        }
        static double Luminance(Color color)
        {
            static double Channel(byte value) { double c = value / 255d; return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
            return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
        }
        var shade = ((SolidColorBrush)FindResource("BackdropShadeBrush")).Color;
        foreach (var panel in new[] { SearchPanel, ImportPanel, ListSurface })
        {
            if (panel.Background is not SolidColorBrush { Color.A: > 0 and < 255 } glass) throw new InvalidOperationException("Eine Glasfläche ist nicht durchlässig.");
            foreach (var background in new[] { Colors.Black, Colors.White })
                foreach (var key in new[] { "TextBrush", "MutedBrush" })
                {
                    double foreground = Luminance(((SolidColorBrush)FindResource(key)).Color), surface = Luminance(Over(glass.Color, Over(shade, background)));
                    double contrast = (Math.Max(foreground, surface) + 0.05) / (Math.Min(foreground, surface) + 0.05);
                    if (contrast < 4.5) throw new InvalidOperationException($"Zu geringer Schriftkontrast auf Glas: {key}, {contrast:N2}:1.");
                }
        }
    }
}
