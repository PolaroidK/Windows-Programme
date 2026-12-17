using System.Runtime.CompilerServices;
using Kontaktkur.Core;

namespace Kontaktkur.Tests.Hilfen;

/// <summary>Eigener Datenordner je Test unter build/kontaktkur/tests/; wird nach dem Test entfernt.</summary>
public sealed class TestOrdner : IDisposable
{
    public TestOrdner()
    {
        Pfad = Path.Combine(Bereich.Wurzel, "..", "..", "build", "kontaktkur", "tests", Guid.NewGuid().ToString("N"));
        Pfad = Path.GetFullPath(Pfad);
        Daten = new Datenordner(Pfad);
    }

    public string Pfad { get; }

    public Datenordner Daten { get; }

    public void Dispose()
    {
        try { Directory.Delete(Pfad, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

/// <summary>Pfade relativ zur Bereichswurzel project/kontaktkur.</summary>
public static class Bereich
{
    public static string Wurzel { get; } = Ermitteln();

    public static string Datei(string relativ) => Path.Combine(Wurzel, relativ);

    private static string Ermitteln([CallerFilePath] string quelle = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(quelle)!, "..", "..", ".."));
}
