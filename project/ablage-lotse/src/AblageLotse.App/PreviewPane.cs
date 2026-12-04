using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AblageLotse.Core;

namespace AblageLotse.App;

/// <summary>Zeigt Text- und Bildvorschauen. Ein neuer Aufruf verdrängt den vorherigen.</summary>
internal sealed class PreviewPane : DockPanel, IDisposable
{
    private static readonly HashSet<string> Pictures = new(".jpg .jpeg .png .bmp .gif .tif .tiff .ico".Split(' '), StringComparer.OrdinalIgnoreCase);
    private readonly TextBlock format = new() { Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
    private readonly TextBox text = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed };
    private readonly Image image = new() { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Visibility = Visibility.Collapsed };
    private CancellationTokenSource? cancellation;
    public string TextContent => text.Text;
    public bool HasImage => image.Source != null && image.Visibility == Visibility.Visible;

    public PreviewPane()
    {
        SetDock(format, Dock.Top); Children.Add(format);
        format.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        var content = new Grid(); content.Children.Add(text); content.Children.Add(image); Children.Add(content);
        System.Windows.Automation.AutomationProperties.SetName(text, "Inhaltsvorschau");
    }

    public void Clear()
    {
        cancellation?.Cancel(); cancellation = null;
        text.Text = ""; text.Visibility = image.Visibility = Visibility.Collapsed; image.Source = null; format.Text = "";
    }

    public async Task LoadAsync(string path, long size, TimeSpan delay = default)
    {
        Clear();
        var current = cancellation = new CancellationTokenSource();
        var token = current.Token;
        try
        {
            // Beim schnellen Blättern mit den Pfeiltasten werden Zwischenschritte nicht geladen.
            if (delay > TimeSpan.Zero) await Task.Delay(delay, token);
            // Geschützte Dateien, auch Bilder, werden nie intern gelesen.
            if (FileFormats.IsSensitive(path)) { text.Text = "Geschützter Inhalt. Bitte extern öffnen."; text.Visibility = Visibility.Visible; format.Text = "Geschützt"; return; }
            format.Text = "Vorschau wird geladen …";
            if (Pictures.Contains(Path.GetExtension(path)) && size <= 32 * 1024 * 1024)
            {
                var bitmap = await Task.Run(() =>
                {
                    using var stream = File.OpenRead(path);
                    var picture = new BitmapImage(); picture.BeginInit(); picture.CacheOption = BitmapCacheOption.OnLoad; picture.DecodePixelWidth = 1200; picture.StreamSource = stream; picture.EndInit(); picture.Freeze(); return picture;
                }, token);
                if (token.IsCancellationRequested) return;
                image.Source = bitmap; image.Visibility = Visibility.Visible; format.Text = "Bildvorschau";
            }
            else
            {
                var result = await PreviewWorker.ReadAsync(path, CancellationToken.None);
                if (token.IsCancellationRequested) return;
                text.Text = result.Text; text.Visibility = Visibility.Visible; format.Text = result.Format + (result.Limited ? " · begrenzter Auszug" : "");
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        { if (!token.IsCancellationRequested) format.Text = "Keine interne Vorschau. Bitte die Datei extern öffnen."; }
    }

    public void Dispose() => Clear();
}
