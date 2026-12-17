using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using Kontaktkur.Core.Kontakte;
using Kontaktkur.ViewModels;
using Kontaktkur.Views;

namespace Kontaktkur;

/// <summary>Hauptfenster; stellt dem Ansichtsmodell die Dialoge bereit.</summary>
public partial class MainWindow : Window, IFensterDienst
{
    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is HauptViewModel modell) modell.Fenster = this;
        };
    }

    /// <summary>Strg+F springt in die Suche der Kontaktliste.</summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            Navigation.SelectedIndex = 0;
            Dispatcher.BeginInvoke(() => Keyboard.Focus(Suchfeld), System.Windows.Threading.DispatcherPriority.Input);
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    public IDisposable KopplungZeigen(string link, IReadOnlyList<string> adressen, Action geschlossen)
    {
        var fenster = new KoppelnFenster(link, adressen) { Owner = this };
        fenster.Closed += (_, _) => geschlossen();
        fenster.Show();
        return new Schliesser(fenster);
    }

    public bool PlanBestaetigen(Aenderungsplan plan) => new VorschauFenster(plan) { Owner = this }.ShowDialog() == true;

    public bool Frage(string text) =>
        MessageBox.Show(this, text, "Kontaktkur", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public void Meldung(string text) => MessageBox.Show(this, text, "Kontaktkur", MessageBoxButton.OK, MessageBoxImage.Information);

    public void OrdnerOeffnen(string pfad) => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{pfad}\"") { UseShellExecute = false });

    private sealed class Schliesser(Window fenster) : IDisposable
    {
        public void Dispose()
        {
            if (fenster.IsLoaded) fenster.Close();
        }
    }
}
