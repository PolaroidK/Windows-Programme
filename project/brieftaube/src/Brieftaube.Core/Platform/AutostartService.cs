using Microsoft.Win32;

namespace Brieftaube.Core.Platform;

/// <summary>
/// Autostart über den Run-Schlüssel des angemeldeten Windows-Benutzers (HKCU); kein Taskplaner, keine
/// Administratorrechte. Der Schlüsselpfad ist für Tests austauschbar.
/// </summary>
public sealed class AutostartService(string executablePath, string valueName, string runKeyPath = AutostartService.RunKey)
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string AutostartArgument = "--autostart";
    /// <summary>Aufruf durch die Deinstallation: nur den Run-Eintrag des Benutzers entfernen, keine Oberfläche.</summary>
    public const string RemoveArgument = "--autostart-entfernen";

    public string Command => $"\"{executablePath}\" {AutostartArgument}";

    public bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(runKeyPath, writable: false);
            return key?.GetValue(valueName) is string value && string.Equals(value, Command, StringComparison.OrdinalIgnoreCase);
        }
    }

    public void Apply(bool enabled)
    {
        if (enabled)
        {
            using var key = Registry.CurrentUser.CreateSubKey(runKeyPath, writable: true);
            key.SetValue(valueName, Command, RegistryValueKind.String);
        }
        else
        {
            using var key = Registry.CurrentUser.OpenSubKey(runKeyPath, writable: true);
            key?.DeleteValue(valueName, throwOnMissingValue: false);
        }
    }
}
