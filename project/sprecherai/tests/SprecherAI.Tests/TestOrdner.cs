namespace SprecherAI.Tests;

/// <summary>
/// Liefert eigene temporäre Testordner unter build/sprecherai/test-temp/ im Repository.
/// Die Testausgabe liegt bereits unter build/sprecherai/; außerhalb davon dient das
/// Temp-Verzeichnis des Systems als Rückfall.
/// </summary>
internal static class TestOrdner
{
    private static readonly string Basis = FindBasis();

    /// <summary>Neuer, noch nicht angelegter Ordnerpfad; <paramref name="name"/> darf Umlaute und Leerzeichen enthalten.</summary>
    public static string Neu(string name) => Path.Combine(Basis, name, Guid.NewGuid().ToString("N"));

    private static string FindBasis()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (string.Equals(directory.Name, "sprecherai", StringComparison.OrdinalIgnoreCase)
                && string.Equals(directory.Parent?.Name, "build", StringComparison.OrdinalIgnoreCase))
                return Path.Combine(directory.FullName, "test-temp");
        }
        return Path.Combine(Path.GetTempPath(), "SprecherAI-Tests");
    }
}
