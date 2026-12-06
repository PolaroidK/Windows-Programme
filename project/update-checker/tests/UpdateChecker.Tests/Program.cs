namespace UpdateChecker.Tests;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args is not ["--vorschau"]) return 2;
        using var preview = new OberflaecheTests();
        await preview.Vorschau();
        return 0;
    }
}
