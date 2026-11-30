using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace UpdateChecker.Tests;

internal static class ThemeTests
{
    internal static IEnumerable<string> Run(Application app, string profile)
    {
        var font = (FontFamily)app.FindResource("AppFont");
        if (font.Source != "Bahnschrift") throw new Exception("Bahnschrift fehlt im zentralen Design.");
        yield return "Design verwendet Bahnschrift";
        var text = new TextBox { Text = "Prüfung mit Umlauten", Width = 300, Height = 42, Style = (Style)app.FindResource(typeof(TextBox)) };
        Layout(text);
        var host = (ScrollViewer)text.Template.FindName("PART_ContentHost", text);
        if (host.ActualHeight < 30 || host.ViewportHeight < 14) throw new Exception("Texteingabe wird durch die Vorlage abgeschnitten.");
        yield return "Textfeld lässt genügend Platz für sichtbare Eingabe";
        var password = new PasswordBox { Password = "synthetic-password", Width = 300, Height = 42, Style = (Style)app.FindResource(typeof(PasswordBox)) };
        Layout(password);
        if (((ScrollViewer)password.Template.FindName("PART_ContentHost", password)).ActualHeight < 30) throw new Exception("Passwortfeld wird abgeschnitten.");
        yield return "Passwortfeld lässt genügend Platz für sichtbare Eingabe";
        var combo = new ComboBox { Width = 160, Height = 36, Style = (Style)app.FindResource(typeof(ComboBox)) };
        combo.Items.Add(new ComboBoxItem { Content = "Windows" }); combo.SelectedIndex = 0; Layout(combo);
        var toggle = Find<ToggleButton>(combo) ?? throw new Exception("Auswahlfeld hat keinen Öffnungsmechanismus.");
        if (toggle.Foreground.ToString() != app.FindResource("InkBrush").ToString()) throw new Exception("Auswahltext ist nicht an die dunkle Palette angepasst.");
        yield return "Auswahlfeld verwendet hellen Text auf dunkler Fläche";
        foreach (var pair in new[] { ("InkBrush", "CardBrush"), ("MutedBrush", "CardBrush"), ("InkBrush", "FieldBrush"), ("OnAccentBrush", "AccentBrush") })
        {
            var foreground = ((SolidColorBrush)app.FindResource(pair.Item1)).Color;
            var background = ((SolidColorBrush)app.FindResource(pair.Item2)).Color;
            var a = Luminance(foreground); var b = Luminance(background);
            if ((Math.Max(a, b) + .05) / (Math.Min(a, b) + .05) < 4.5) throw new Exception("Unzureichender Textkontrast: " + pair);
        }
        yield return "Dunkle Felder und Schaltflächen haben lesbaren Textkontrast";
        foreach (var label in new[] { "Plattform", "Anwendung", "Variante", "Vorhanden", "Verfügbar", "Status", "Hinweis" })
        {
            var width = UpdateChecker.Services.TableLayout.HeaderWidth(label, font, 13);
            if (width < 28 || double.IsNaN(width)) throw new Exception("Ungültige Tabellenbreite.");
        }
        yield return "Tabellenbreiten berücksichtigen Bahnschrift und Innenabstand";
        var isolated = new UpdateChecker.Services.SettingsService(profile);
        var window = new MainWindow(isolated, null, new UpdateChecker.Services.ComparisonService(() => []));
        var grid = (DataGrid)window.FindName("ResultsGrid");
        var order = grid.Columns.OrderBy(c => c.DisplayIndex).Select(c => c.Header?.ToString()).ToArray();
        if (!order.SequenceEqual(new[] { "Anwendung", "Plattform", "Vorhanden", "Verfügbar", "Status", "Hinweis", "Variante" })) throw new Exception("Tabellenspalten stehen in falscher Reihenfolge.");
        if (window.Width != 1040 || window.FontSize < 14) throw new Exception("Fensterbreite oder Grundschrift stimmen nicht.");
        grid.ItemsSource = new[] {
            new UpdateChecker.Models.UpdateEntry { Name = "Anwendung mit einem längeren Namen", Platform = "Windows", InstalledVersion = "1.0", AvailableVersion = "2.0", Status = "Installationsdatei fehlt", Detail = "Ein längerer Hinweis auf die Installationsdatei", Variant = "WATCH" }
        };
        grid.Columns.Single(c => c.Header?.ToString() == "Status").Width = new DataGridLength(
            UpdateChecker.Services.TableLayout.StatusWidth(new[] { "Installationsdatei fehlt" }, font, 13));
        foreach (var width in new[] { 775d, 675d, 1100d })
        {
            grid.Measure(new Size(width, 400)); grid.Arrange(new Rect(0, 0, width, 400)); grid.UpdateLayout();
            var headers = Descendants<DataGridColumnHeader>(grid).Where(h => h.Column != null).ToArray();
            var cells = Descendants<DataGridCell>(grid).ToArray();
            if (headers.Length != 7 || cells.Length != 7) throw new Exception("Nicht alle sieben Spalten sind sichtbar.");
            foreach (var header in headers)
            {
                var cell = cells.Single(c => c.Column == header.Column);
                var left = header.TransformToAncestor(grid).Transform(new Point()).X;
                var cellLeft = cell.TransformToAncestor(grid).Transform(new Point()).X;
                if (Math.Abs(left - cellLeft) > 1 || Math.Abs(header.ActualWidth - cell.ActualWidth) > 1)
                    throw new Exception("Überschrift und Daten sind versetzt: " + header.Content);
                if (left + header.ActualWidth > width + 1 || left < -1)
                    throw new Exception($"Spalte liegt außerhalb der Tabelle: {header.Content}; links {left}, Breite {header.ActualWidth}, Tabelle {width}");
                if (cell.Padding.Left < 8) throw new Exception("Innenabstand der Tabellenzelle fehlt.");
            }
        }
        yield return "Gefüllte Tabelle hält alle sieben Spalten bei schmalen und breiten Fenstern deckungsgleich";
        window.Close();
        yield return "WPF-Fenster verwendet die gewünschte Spaltenreihenfolge und kompakte Maße";
    }
    private static void Layout(FrameworkElement control) { control.ApplyTemplate(); control.Measure(new Size(control.Width, control.Height)); control.Arrange(new Rect(0, 0, control.Width, control.Height)); control.UpdateLayout(); }
    private static T? Find<T>(DependencyObject node) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) { var child = VisualTreeHelper.GetChild(node, i); if (child is T result) return result; if (Find<T>(child) is T nested) return nested; }
        return null;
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
}
