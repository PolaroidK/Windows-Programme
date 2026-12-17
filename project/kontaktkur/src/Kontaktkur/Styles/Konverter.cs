using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Kontaktkur.Styles;

/// <summary>true oder eine Zahl größer 0 wird sichtbar; mit Umkehren genau andersherum. Auch null gilt als „nein“.</summary>
public sealed class Sichtbarkeit : IValueConverter
{
    public bool Umkehren { get; set; }

    public object Convert(object? wert, Type ziel, object? parameter, CultureInfo kultur)
    {
        var ja = wert switch
        {
            bool b => b,
            int n => n > 0,
            string s => s.Length > 0,
            null => false,
            _ => true,
        };
        return ja != Umkehren ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? wert, Type ziel, object? parameter, CultureInfo kultur) => throw new NotSupportedException();
}
