using Kontaktkur.Core;
using System.Windows;
using Kontaktkur.Core.Kontakte;

namespace Kontaktkur.Views;

/// <summary>Vorschau aller Änderungen vor der Übertragung.</summary>
public partial class VorschauFenster : Window
{
    public VorschauFenster(Aenderungsplan plan)
    {
        InitializeComponent();
        Liste.ItemsSource = plan.Eintraege;
        var personen = plan.Eintraege.Select(e => e.Person).Distinct().Count();
        Zusammenfassung.Text =
            $"{Anzahl.Text(plan.Anzahl, "Änderung", "Änderungen")} bei {Anzahl.Text(personen, "Person", "Personen")}. Vorher wird alles gesichert.";
    }

    private void Bestaetigen(object sender, RoutedEventArgs e) => DialogResult = true;
}
