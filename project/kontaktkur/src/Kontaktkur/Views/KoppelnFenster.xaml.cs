using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using QRCoder;

namespace Kontaktkur.Views;

/// <summary>Zeigt den Kopplungslink als QR-Code.</summary>
public partial class KoppelnFenster : Window
{
    private readonly string _link;

    public KoppelnFenster(string link, IReadOnlyList<string> adressen)
    {
        InitializeComponent();
        _link = link;
        Code.Source = QrBild(link);
        Adressen.Text = $"PC: {Environment.MachineName}, erreichbar unter {string.Join(", ", adressen)}";
    }

    internal static BitmapImage QrBild(string text)
    {
        using var erzeuger = new QRCodeGenerator();
        using var daten = erzeuger.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(daten).GetGraphic(10);
        var bild = new BitmapImage();
        bild.BeginInit();
        bild.CacheOption = BitmapCacheOption.OnLoad;
        bild.StreamSource = new MemoryStream(png);
        bild.EndInit();
        bild.Freeze();
        return bild;
    }

    private void LinkKopieren(object sender, RoutedEventArgs e) => Clipboard.SetText(_link);

    private void Abbrechen(object sender, RoutedEventArgs e) => Close();
}
