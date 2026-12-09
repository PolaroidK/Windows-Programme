namespace Brieftaube.Tests;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is not ["--vorschau"]) return 2;
        Vorschau.Erzeugen();
        return 0;
    }
}
