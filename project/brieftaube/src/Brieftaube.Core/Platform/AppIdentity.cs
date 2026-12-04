namespace Brieftaube.Core.Platform;

/// <summary>
/// Technische Kennung im gemeinsamen Kennungsraum de.solvex.&lt;name&gt; (wie die Android-Pakete): Instanzsperre,
/// AppUserModelID, Autostart-Wert, Anmeldeeintrag, Programmdatenordner und User-Agent. Anzeigename bleibt „Brieftaube“.
/// </summary>
public static class AppIdentity
{
    public const string Id = "de.solvex.brieftaube";
    public const string DisplayName = "Brieftaube";
}
