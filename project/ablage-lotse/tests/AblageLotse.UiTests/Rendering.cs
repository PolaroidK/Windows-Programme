using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AblageLotse.UiTests;

/// <summary>Rendert echte Fenstervorlagen unsichtbar, ohne den aktiven Desktop zu verwenden.</summary>
internal static class Rendering
{
    public static FrameworkElement Prepare(Window window, int width, int height)
    {
        window.Width = width; window.Height = height;
        window.ApplyTemplate();
        if (window.Template.FindName("WindowRoot", window) is not FrameworkElement)
        {
            // Ein unsichtbares Handle materialisiert das echte Fenstertemplate, ohne Show aufzurufen.
            new WindowInteropHelper(window).EnsureHandle(); window.ApplyTemplate();
        }
        var root = (FrameworkElement)window.Template.FindName("WindowRoot", window);
        root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
        return root;
    }

    public static void Save(Visual content, int width, int height, string path)
    {
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(content);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var output = File.Create(path); encoder.Save(output);
    }
}
