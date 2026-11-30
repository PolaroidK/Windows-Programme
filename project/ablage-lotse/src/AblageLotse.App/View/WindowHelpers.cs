using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using AblageLotse.Core;

namespace AblageLotse.App;

internal static class VisualTree
{
    public static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T value) yield return value;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }
    public static T? FindParent<T>(DependencyObject node) where T : DependencyObject
    {
        for (var parent = node; parent != null; parent = VisualTreeHelper.GetParent(parent)) if (parent is T found) return found;
        return null;
    }
}

/// <summary>Farben der hellen und dunklen Darstellung.</summary>
internal static class ThemePalette
{
    private static readonly (string Key, string Light, string Dark)[] Colors =
    [
        ("CanvasBrush", "#EEE7DD", "#142039"), ("SurfaceBrush", "#FFFDF9", "#202C43"), ("TextBrush", "#101C2D", "#F2F4F8"), ("MutedBrush", "#152238", "#BDC6D5"),
        ("LineBrush", "#DCD4CA", "#414D64"), ("AccentBrush", "#96562E", "#E0AC75"), ("OnAccentBrush", "#FFFFFF", "#17233A"), ("SoftBrush", "#F0E3D4", "#3B302B"),
        ("BackdropShadeBrush", "#66EEE7DD", "#88142039"), ("GlassPanelBrush", "#66D4CDC2", "#A317263E"), ("GlassImportBrush", "#70D4CDC2", "#AD3B302B"),
        ("GlassControlBrush", "#18D4CDC2", "#40202C43"), ("GlassLineBrush", "#4096562E", "#40CFD8E5")
    ];

    /// <param name="choice">0 folgt Windows, 1 ist hell, 2 ist dunkel.</param>
    public static void Apply(int choice)
    {
        bool dark = choice == 2 || choice == 0 && WindowsUsesDark();
        foreach (var (key, light, night) in Colors)
            Application.Current.Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? night : light));
    }
    private static bool WindowsUsesDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
    }
}

/// <summary>Merkt Fenstergröße und Position und stellt sie nur erreichbar wieder her.</summary>
internal static class WindowPlacement
{
    public static void Restore(Window window, AppSettings settings)
    {
        if (settings.Width is not >= 980 || settings.Height is not >= 650 || settings.Left is not { } left || settings.Top is not { } top) return;
        // Nur übernehmen, wenn die Titelleiste auf den angeschlossenen Bildschirmen erreichbar ist.
        if (left + 200 < SystemParameters.VirtualScreenLeft || left > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 200 ||
            top < SystemParameters.VirtualScreenTop || top > SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 80) return;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = left; window.Top = top; window.Width = settings.Width.Value; window.Height = settings.Height.Value;
        if (settings.Maximized) window.WindowState = WindowState.Maximized;
    }
    public static AppSettings Capture(Window window, AppSettings settings)
    {
        var bounds = window.WindowState == WindowState.Normal ? new Rect(window.Left, window.Top, window.Width, window.Height) : window.RestoreBounds;
        return bounds.IsEmpty || double.IsNaN(bounds.Left) || double.IsNaN(bounds.Top) ? settings
            : settings with { Left = bounds.Left, Top = bounds.Top, Width = bounds.Width, Height = bounds.Height, Maximized = window.WindowState == WindowState.Maximized };
    }
}

/// <summary>Öffnet Dateien bewusst mit Windows-Programmen oder im Explorer.</summary>
internal static class ExternalPrograms
{
    public static void Open(string path, IUserPrompts prompts)
    {
        ArchiveRepository.AssertNoLinks(path);
        if (FileFormats.IsExecutable(path) && !prompts.Confirm("Diese Datei kann Code ausführen oder Einstellungen ändern. Bewusst mit dem zugeordneten Programm öffnen?", "Datei öffnen")) return;
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1155)
        {
            // Ohne Dateizuordnung bietet Windows die Programmauswahl an.
            Process.Start(new ProcessStartInfo("rundll32.exe", "shell32.dll,OpenAs_RunDLL " + path) { UseShellExecute = false });
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { prompts.SetStatus("Öffnen abgebrochen."); }
    }

    /// <summary>Wie Open, meldet Fehler aber verständlich statt sie weiterzugeben.</summary>
    public static void TryOpen(Func<string> resolve, IUserPrompts prompts)
    {
        try { Open(resolve(), prompts); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or Win32Exception or InvalidOperationException or UnauthorizedAccessException)
        { prompts.ShowError("Die Datei konnte nicht geöffnet werden. Bitte Dateibestand und Windows-Dateizuordnung prüfen.", "Datei öffnen"); }
    }

    public static void Reveal(Func<string> resolve, IUserPrompts prompts)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + resolve() + "\"") { UseShellExecute = true }); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or Win32Exception) { prompts.SetStatus("Explorer konnte nicht geöffnet werden."); }
    }
}

/// <summary>Offene Bearbeitungsfenster; je Datei höchstens eines.</summary>
internal sealed class EditorHost(IUserPrompts prompts)
{
    private readonly Dictionary<string, EditorWindow> editors = new(StringComparer.OrdinalIgnoreCase);
    public void Open(ArchiveRepository repository, ArchiveFile file)
    {
        if (editors.TryGetValue(file.FullPath, out var existing)) { existing.Activate(); return; }
        var editor = new EditorWindow(repository, file.RelativePath, () => ExternalPrograms.TryOpen(() => repository.Resolve(file.RelativePath), prompts));
        editors[file.FullPath] = editor;
        editor.Closed += (_, _) => editors.Remove(file.FullPath);
        editor.Show();
    }
    /// <summary>Ungespeicherte Änderungen dürfen das Beenden aufhalten.</summary>
    public bool CloseAll()
    {
        foreach (var editor in editors.Values.ToArray()) editor.Close();
        return editors.Count == 0;
    }
}
