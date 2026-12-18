using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace Kontaktkur.Styles;

/// <summary>
/// Macht eine Auswahlliste zum Menü: Die Wahl eines Eintrags führt den Befehl mit diesem Eintrag aus, danach steht die
/// Liste wieder leer da. Eine an <see cref="Selector.SelectedItem"/> gebundene Auswahl, die sich selbst zurücksetzt,
/// ließe die Anzeige der Liste auf dem gewählten Eintrag stehen.
/// </summary>
public static class Auswahlbefehl
{
    public static readonly DependencyProperty BefehlProperty =
        DependencyProperty.RegisterAttached("Befehl", typeof(ICommand), typeof(Auswahlbefehl), new PropertyMetadata(null, BefehlGeaendert));

    public static ICommand? GetBefehl(DependencyObject element) => (ICommand?)element.GetValue(BefehlProperty);

    public static void SetBefehl(DependencyObject element, ICommand? wert) => element.SetValue(BefehlProperty, wert);

    private static void BefehlGeaendert(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not Selector liste) return;
        liste.SelectionChanged -= Gewaehlt;
        if (e.NewValue is not null) liste.SelectionChanged += Gewaehlt;
    }

    private static void Gewaehlt(object sender, SelectionChangedEventArgs e)
    {
        var liste = (Selector)sender;
        if (liste.SelectedItem is not { } eintrag) return;
        if (GetBefehl(liste) is { } befehl && befehl.CanExecute(eintrag)) befehl.Execute(eintrag);
        // Erst nach dem Abschluss dieser Auswahl zurücksetzen, sonst übergeht die Liste die Änderung.
        liste.Dispatcher.BeginInvoke(() => liste.SelectedIndex = -1, DispatcherPriority.Input);
    }
}
