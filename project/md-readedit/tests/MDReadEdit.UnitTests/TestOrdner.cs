using System.IO;

namespace MDReadEdit.UnitTests;

/// <summary>Eigener temporärer Ordner unter build/ (Testausgabe), der nach dem Test entfernt wird.</summary>
internal sealed class TestOrdner : IDisposable
{
    internal TestOrdner()
    {
        Pfad = Path.Combine(AppContext.BaseDirectory, "testdaten", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Pfad);
    }

    internal string Pfad { get; }

    internal string Datei(string name) => Path.Combine(Pfad, name);

    public void Dispose()
    {
        if (Directory.Exists(Pfad)) Directory.Delete(Pfad, recursive: true);
    }
}
