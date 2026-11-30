using AblageLotse.Core;

namespace AblageLotse.App;

/// <summary>Gemeinsamer Zugang zum isolierten Dokumentleser für Suchindex und Vorschau.</summary>
internal static class PreviewWorker
{
    private static readonly DocumentReaderClient reader = new(Path.Combine(AppContext.BaseDirectory, "AblageLotse.Reader.exe"));
    public static Task<ContentPreview> ReadAsync(string path, CancellationToken cancellation = default) => reader.ReadAsync(path, cancellation);
    public static void Shutdown() => reader.Dispose();
}
