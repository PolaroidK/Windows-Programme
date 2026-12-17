using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace Kontaktkur.Styles;

/// <summary>
/// Hell- oder Dunkelmodus nach der Windows-Einstellung „App-Modus“: tauscht das Farbwörterbuch aus und färbt die
/// Titelleisten aller Fenster passend. Folgt einem Wechsel in Windows ohne Neustart.
/// </summary>
public static class Erscheinungsbild
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private static readonly Uri Hell = new("pack://application:,,,/Kontaktkur;component/Styles/Farben.Hell.xaml");
    private static readonly Uri Dunkel = new("pack://application:,,,/Kontaktkur;component/Styles/Farben.Dunkel.xaml");
    private static readonly Uri Komponenten = new("pack://application:,,,/Kontaktkur;component/Styles/Theme.xaml");

    public static bool IstDunkel { get; private set; }

    /// <summary>Lädt Farben und Komponenten in die Anwendung und beobachtet die Windows-Einstellung.</summary>
    public static void Einrichten(Application anwendung)
    {
        Anwenden(anwendung, WindowsIstDunkel());
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == UserPreferenceCategory.General)
                anwendung.Dispatcher.BeginInvoke(() => Anwenden(anwendung, WindowsIstDunkel()));
        };
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) => Titelleiste((Window)s)));
    }

    public static void Anwenden(Application anwendung, bool dunkel)
    {
        IstDunkel = dunkel;
        var woerterbuecher = anwendung.Resources.MergedDictionaries;
        woerterbuecher.Clear();
        woerterbuecher.Add(new ResourceDictionary { Source = dunkel ? Dunkel : Hell });
        woerterbuecher.Add(new ResourceDictionary { Source = Komponenten });
        foreach (Window fenster in anwendung.Windows) Titelleiste(fenster);
    }

    private static bool WindowsIstDunkel()
    {
        using var schluessel = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return schluessel?.GetValue("AppsUseLightTheme") is int hell && hell == 0;
    }

    private static void Titelleiste(Window fenster)
    {
        var handle = new WindowInteropHelper(fenster).Handle;
        if (handle == IntPtr.Zero) return;
        var wert = IstDunkel ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref wert, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr fenster, int attribut, ref int wert, int groesse);
}
