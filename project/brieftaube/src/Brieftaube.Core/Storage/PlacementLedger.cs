using System.Text.Json;

namespace Brieftaube.Core.Storage;

/// <summary>Eine von Brieftaube abgelegte Release-Datei: vollständiger Pfad, SHA-256 beim Ablegen und Version.</summary>
public sealed record PlacedFile(string Path, string Sha256, string Version);

/// <summary>
/// Ablagebuch: welche Dateien Brieftaube je Produkt (owner/repo#bereich) selbst abgelegt hat. Nur Dateien aus diesem
/// Buch, die seit dem Ablegen bytegleich geblieben sind, darf eine neuere Version ersetzen oder entfernen; alles andere
/// in der Ablage bleibt unangetastet. Geht das Buch verloren, bleiben ältere Dateien nur liegen – nichts wird falsch gelöscht.
/// </summary>
public sealed class PlacementLedger
{
    private readonly Dictionary<string, List<PlacedFile>> _products;
    private readonly Lock _gate = new();

    public PlacementLedger() : this(new Dictionary<string, List<PlacedFile>>(StringComparer.Ordinal)) { }

    private PlacementLedger(Dictionary<string, List<PlacedFile>> products) => _products = products;

    /// <summary>Die für ein Produkt verzeichneten Dateien.</summary>
    public IReadOnlyList<PlacedFile> FilesOf(string productKey)
    {
        lock (_gate) return _products.TryGetValue(productKey, out var files) ? files.ToList() : new List<PlacedFile>();
    }

    /// <summary>Ersetzt die Einträge eines Produkts; eine leere Liste entfernt das Produkt.</summary>
    public void Set(string productKey, IEnumerable<PlacedFile> files)
    {
        var list = files.GroupBy(file => file.Path, StringComparer.OrdinalIgnoreCase).Select(group => group.Last()).ToList();
        lock (_gate)
        {
            if (list.Count == 0) _products.Remove(productKey);
            else _products[productKey] = list;
        }
    }

    public static PlacementLedger Load(string path, ILog log)
    {
        try
        {
            if (!File.Exists(path)) return new PlacementLedger();
            var stored = JsonSerializer.Deserialize<Dictionary<string, List<PlacedFile>>>(File.ReadAllBytes(path));
            return new PlacementLedger(new Dictionary<string, List<PlacedFile>>(stored ?? new Dictionary<string, List<PlacedFile>>(), StringComparer.Ordinal));
        }
        catch (JsonException exception)
        {
            // Ohne Buch wird nur nichts Älteres entfernt; die Ablage selbst bleibt korrekt.
            log.Warn($"Ablagebuch unlesbar, es wird neu aufgebaut: {exception.Message}");
            return new PlacementLedger();
        }
    }

    public void Save(string path)
    {
        Dictionary<string, List<PlacedFile>> snapshot;
        lock (_gate) snapshot = _products.ToDictionary(entry => entry.Key, entry => entry.Value.ToList(), StringComparer.Ordinal);
        AtomicFile.WriteJson(path, snapshot);
    }
}
