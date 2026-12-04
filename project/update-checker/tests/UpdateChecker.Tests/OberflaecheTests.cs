using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using UpdateChecker.Models;
using UpdateChecker.Services;
using Xunit;

namespace UpdateChecker.Tests;

/// <summary>Stufe 3, Einheit oberflaeche: Lesbarkeit des Designs, Tabellenlayout und Filterbedienung im echten Hauptfenster.</summary>
[Collection("WPF")]
public sealed class OberflaecheTests : IDisposable
{
    private readonly TestOrdner _ordner = new();

    [Fact(DisplayName = "Eingabefelder werden nicht abgeschnitten und Text hat ausreichenden Kontrast")]
    [Trait("Category", "Funktion:oberflaeche")]
    public Task EingabenUndKontrast() => WpfHost.RunAsync(() =>
    {
        var app = Application.Current;
        var text = new TextBox { Text = "Prüfung mit Umlauten", Width = 300, Height = 42, Style = (Style)app.FindResource(typeof(TextBox)) };
        Layout(text);
        var host = (ScrollViewer)text.Template.FindName("PART_ContentHost", text);
        Assert.True(host.ActualHeight >= 30 && host.ViewportHeight >= 14, "Texteingabe wird durch die Vorlage abgeschnitten.");
        var password = new PasswordBox { Password = "synthetic-password", Width = 300, Height = 42, Style = (Style)app.FindResource(typeof(PasswordBox)) };
        Layout(password);
        Assert.True(((ScrollViewer)password.Template.FindName("PART_ContentHost", password)).ActualHeight >= 30, "Passwortfeld wird abgeschnitten.");

        foreach (var (foreground, background) in new[] { ("InkBrush", "CardBrush"), ("MutedBrush", "CardBrush"), ("InkBrush", "FieldBrush"), ("OnAccentBrush", "AccentBrush") })
        {
            var a = Luminance(((SolidColorBrush)app.FindResource(foreground)).Color);
            var b = Luminance(((SolidColorBrush)app.FindResource(background)).Color);
            Assert.True((Math.Max(a, b) + .05) / (Math.Min(a, b) + .05) >= 4.5, $"Unzureichender Textkontrast: {foreground} auf {background}");
        }
    });

    [Fact(DisplayName = "Gefüllte Tabelle hält alle sieben Spalten bei schmalen und breiten Fenstern deckungsgleich")]
    [Trait("Category", "Funktion:oberflaeche")]
    public Task TabelleBleibtDeckungsgleich() => WpfHost.RunAsync(() =>
    {
        var window = new MainWindow(new SettingsService(_ordner.Folder("profil")), null, new ComparisonService(() => []));
        try
        {
            var grid = WpfHost.Control<DataGrid>(window, "ResultsGrid");
            grid.ItemsSource = new[]
            {
                new UpdateEntry { Name = "Anwendung mit einem längeren Namen", Platform = "Windows", InstalledVersion = "1.0", AvailableVersion = "2.0", Status = "Installationsdatei fehlt", Detail = "Ein längerer Hinweis auf die Installationsdatei", Variant = "WATCH" }
            };
            grid.Columns.Single(c => c.Header?.ToString() == "Status").Width =
                new DataGridLength(TableLayout.StatusWidth(["Installationsdatei fehlt"], (FontFamily)Application.Current.FindResource("AppFont"), 13));
            foreach (var width in new[] { 675d, 775d, 1100d })
            {
                grid.Measure(new Size(width, 400)); grid.Arrange(new Rect(0, 0, width, 400)); grid.UpdateLayout();
                var headers = Descendants<DataGridColumnHeader>(grid).Where(h => h.Column != null).ToArray();
                var cells = Descendants<DataGridCell>(grid).ToArray();
                Assert.Equal(7, headers.Length);
                Assert.Equal(7, cells.Length);
                foreach (var header in headers)
                {
                    var cell = cells.Single(c => c.Column == header.Column);
                    var left = header.TransformToAncestor(grid).Transform(new Point()).X;
                    Assert.True(Math.Abs(left - cell.TransformToAncestor(grid).Transform(new Point()).X) <= 1 && Math.Abs(header.ActualWidth - cell.ActualWidth) <= 1, $"Überschrift und Daten sind versetzt: {header.Content}");
                    Assert.True(left >= -1 && left + header.ActualWidth <= width + 1, $"Spalte liegt außerhalb der Tabelle: {header.Content} bei Breite {width}");
                    Assert.True(cell.Padding.Left >= 8, "Innenabstand der Tabellenzelle fehlt.");
                }
            }
        }
        finally { window.Close(); }
    });

    [Fact(DisplayName = "Plattformnavigation und Suche filtern die angezeigten Ergebnisse")]
    [Trait("Category", "Funktion:oberflaeche")]
    public Task NavigationUndSuche() => WpfHost.RunAsync(async () =>
    {
        var android = _ordner.Folder("android");
        Fixtures.Package(android, "Demo/App/Demo_1.0_APP.apk", "org.example.demo", "1.0");
        Fixtures.Package(android, "Demo/Watch/Demo_2.0_WATCH.apk", "org.example.demo", "2.0");
        var settings = new SettingsService(_ordner.Folder("profil"));
        settings.Save(new AppSettings { AndroidFolder = android, AutoCheck = false, RememberLogin = false, SolvexEmail = "qa@example.invalid" });
        using var http = WpfHost.Client();
        var solvex = new SolvexService(settings, http);
        await solvex.SignInAsync("qa@example.invalid", "synthetic-password", false);
        var window = WpfHost.Window(settings, solvex);
        try
        {
            await WpfHost.CompareAsync(window);
            if (Environment.GetEnvironmentVariable("UPDATECHECKER_VORSCHAU") == "1") await VorschauAsync(window);
            var grid = WpfHost.Control<DataGrid>(window, "ResultsGrid");
            WpfHost.Control<Button>(window, "WindowsNav").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Single(grid.Items);
            WpfHost.Control<Button>(window, "AndroidNav").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(2, grid.Items.Count);
            WpfHost.Control<TextBox>(window, "SearchBox").Text = "nicht vorhanden";
            Assert.Empty(grid.Items);
            WpfHost.Control<TextBox>(window, "SearchBox").Text = "Demo";
            Assert.Equal(2, grid.Items.Count);
        }
        finally { window.Close(); }
    });

    /// <summary>Nur auf Wunsch (UPDATECHECKER_VORSCHAU=1): rendert das Fenster nach build/update-checker/preview-candidate.png.</summary>
    private static async Task VorschauAsync(Window window)
    {
        window.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = new FileStream(Path.Combine(TestOrdner.Build, "preview-candidate.png"), FileMode.Create);
        encoder.Save(output);
    }

    private static void Layout(FrameworkElement control)
    {
        control.ApplyTemplate();
        control.Measure(new Size(control.Width, control.Height));
        control.Arrange(new Rect(0, 0, control.Width, control.Height));
        control.UpdateLayout();
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject node) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is T found) yield return found;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte value) { var n = value / 255d; return n <= .04045 ? n / 12.92 : Math.Pow((n + .055) / 1.055, 2.4); }
        return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
    }

    public void Dispose() => _ordner.Dispose();
}
