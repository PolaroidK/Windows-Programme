namespace AblageLotse.UiTests;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args is not ["--vorschau"]) return 2;
        var preview = new Vorschau();
        await preview.Ansicht("light", "light", "", null, false, false, null);
        await preview.Ansicht("overview", "dark", "", null, false, false, null);
        await preview.Ansicht("dark", "dark", "Knuddels/Radio/Sendung", "Sendungsplan-01.md", false, false, null);
        await preview.Ansicht("compact", "dark", "Knuddels/Radio/Sendung", "Sendungsplan-01.md", true, false, null);
        await preview.Ansicht("busy", "dark", "", null, true, true, null);
        await preview.Ansicht("drag", "dark", "Knuddels/Radio", "Logo-Beispiel.png", false, false, "Gestaltung");
        return 0;
    }
}
