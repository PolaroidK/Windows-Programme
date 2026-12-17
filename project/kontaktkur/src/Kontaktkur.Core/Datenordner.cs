namespace Kontaktkur.Core;

/// <summary>
/// Persönliche Daten des Programms unter %LOCALAPPDATA%\de.solvex.kontaktkur: Serverzertifikat, Kopplungen und
/// Sicherungen. Tests übergeben einen eigenen Ordner.
/// </summary>
public sealed class Datenordner
{
    public const string Kennung = "de.solvex.kontaktkur";

    public Datenordner(string pfad)
    {
        Pfad = pfad;
        Directory.CreateDirectory(pfad);
    }

    public string Pfad { get; }

    public string Zertifikat => Path.Combine(Pfad, "server.pfx.dpapi");

    public string Kopplungen => Path.Combine(Pfad, "kopplungen.json");

    public string Sicherungen => Path.Combine(Pfad, "Sicherungen");

    public static Datenordner Standard() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Kennung));

    /// <summary>Schreibt eine Datei über eine temporäre Datei im selben Ordner, damit nie ein halber Stand liegen bleibt.</summary>
    public static void AtomarSchreiben(string ziel, ReadOnlySpan<byte> inhalt)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ziel)!);
        var temp = ziel + ".tmp";
        using (var datei = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            datei.Write(inhalt);
            datei.Flush(flushToDisk: true);
        }
        File.Move(temp, ziel, overwrite: true);
    }
}
