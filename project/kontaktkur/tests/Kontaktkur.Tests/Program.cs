namespace Kontaktkur.Tests;

/// <summary>Einstieg nur für die Vorschau: <c>dotnet run … -- --vorschau</c>.</summary>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        using var vorschau = new OberflaecheTests();
        switch (args)
        {
            case ["--vorschau"]:
                await vorschau.Vorschau("preview-candidate", dunkel: false, bereich: 0);
                return 0;
            case ["--vorschau-alle"]:
                // Prüfbilder aller Bereiche in hell und dunkel, nur zur Sichtprüfung.
                foreach (var dunkel in new[] { false, true })
                    for (var bereich = 0; bereich < 4; bereich++)
                        await vorschau.Vorschau($"preview-{(dunkel ? "dunkel" : "hell")}-{bereich}", dunkel, bereich,
                            vorgemerkt: bereich == 0, dialoge: bereich == 0);
                return 0;
            default:
                return 2;
        }
    }
}
