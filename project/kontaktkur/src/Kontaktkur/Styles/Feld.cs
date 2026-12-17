using System.Windows;

namespace Kontaktkur.Styles;

/// <summary>Angehängte Eigenschaften für Eingabefelder: ein optionales Symbol vor dem Text, etwa die Lupe im Suchfeld.</summary>
public static class Feld
{
    public static readonly DependencyProperty SymbolProperty =
        DependencyProperty.RegisterAttached("Symbol", typeof(string), typeof(Feld), new PropertyMetadata(""));

    public static string GetSymbol(DependencyObject element) => (string)element.GetValue(SymbolProperty);

    public static void SetSymbol(DependencyObject element, string wert) => element.SetValue(SymbolProperty, wert);
}
