using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace AblageLotse.Core;

/// <summary>Ergebnis einer Löschung. Bei einem Teilfehler nennt Failure die Ursache; bereits gelöschte Einträge bleiben wiederherstellbar.</summary>
public sealed record EntryDeletion(IReadOnlyList<WindowsRecycleBin.Receipt> Receipts, Exception? Failure);

/// <summary>Löschen und Wiederherstellen einzelner Einträge sowie das Bearbeiten von Textdateien.</summary>
public sealed partial class ArchiveRepository
{
    [SupportedOSPlatform("windows")]
    public async Task<EntryDeletion> RecycleEntriesAsync(IEnumerable<string> entries, CancellationToken cancellation = default)
    {
        var paths = entries.Select(ArchiveBrowser.ValidateFolder).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        paths = paths.Where(p => !paths.Any(other => p.StartsWith(other + "/", StringComparison.OrdinalIgnoreCase))).ToArray();
        if (paths.Any(p => p.Length == 0 || ArchiveAreas.IsArea(p)))
            throw new InvalidDataException("Hauptablagen werden über „Ablage löschen …“ in der Übersicht entfernt.");
        if (paths.Any(p => p.Split('/').Any(part => part.StartsWith(".ablagelotse-", StringComparison.OrdinalIgnoreCase))))
            throw new InvalidDataException("Interne Markierungen werden nicht einzeln gelöscht.");
        await mutation.WaitAsync(cancellation);
        try
        {
            // Den gesamten Auftrag prüfen, bevor der erste Eintrag in den Papierkorb wandert.
            foreach (var path in paths)
            {
                var full = Resolve(path);
                if (Directory.Exists(full)) AssertMovableDirectory(full, cancellation);
                else if (!File.Exists(full)) throw new FileNotFoundException("Ein ausgewählter Eintrag ist nicht mehr vorhanden. Bitte die Ansicht aktualisieren.");
            }
            var receipts = new List<WindowsRecycleBin.Receipt>();
            foreach (var path in paths)
            {
                try
                {
                    cancellation.ThrowIfCancellationRequested();
                    receipts.Add(await WindowsRecycleBin.RecycleAsync(Resolve(path), cancellation));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or OperationCanceledException)
                {
                    return new(receipts, ex is COMException ? new IOException($"„{Path.GetFileName(path)}“ konnte nicht in den Papierkorb verschoben werden. Bitte die Datei in anderen Programmen schließen.", ex) : ex);
                }
            }
            return new(receipts, null);
        }
        finally { mutation.Release(); }
    }

    [SupportedOSPlatform("windows")]
    public async Task RestoreEntriesAsync(IEnumerable<WindowsRecycleBin.Receipt> receipts, CancellationToken cancellation = default)
    {
        await mutation.WaitAsync(cancellation);
        try
        {
            foreach (var receipt in receipts)
            {
                var target = Resolve(Path.GetRelativePath(Root, receipt.OriginalPath).Replace('\\', '/'));
                if (!Directory.Exists(Path.GetDirectoryName(target))) throw new DirectoryNotFoundException("Der ursprüngliche Ordner ist nicht mehr vorhanden. Der Eintrag bleibt im Windows-Papierkorb.");
                try { await WindowsRecycleBin.RestoreAsync(receipt with { OriginalPath = target }, cancellation); }
                catch (COMException ex) { throw new IOException("Windows konnte den Eintrag nicht wiederherstellen. Bitte im Windows-Papierkorb nachsehen.", ex); }
            }
        }
        finally { mutation.Release(); }
    }

    public async Task<TextDocument> LoadTextAsync(string relative, CancellationToken cancellation = default)
    {
        var path = Resolve(relative);
        if (!TextDocument.CanEdit(path, new FileInfo(path).Length)) throw new InvalidDataException("Diese Datei wird nicht im Programm bearbeitet. Bitte mit einem Windows-Programm öffnen.");
        return TextDocument.Parse(await File.ReadAllBytesAsync(path, cancellation));
    }

    /// <summary>Legt die eigene Fassung neben der zwischenzeitlich geänderten Datei ab, ohne etwas zu überschreiben.</summary>
    public async Task<string> SaveTextCopyAsync(string relative, TextDocument loaded, string text, CancellationToken cancellation = default)
    {
        await mutation.WaitAsync(cancellation);
        try
        {
            var name = $"{Path.GetFileNameWithoutExtension(relative)} (meine Fassung {DateTime.Now:yyyy-MM-dd HH-mm-ss}){Path.GetExtension(relative)}";
            var target = ArchiveBrowser.Parent(relative) + "/" + name;
            await using var output = new FileStream(Resolve(target), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await output.WriteAsync(loaded.Encode(text), cancellation);
            return target;
        }
        finally { mutation.Release(); }
    }

    /// <summary>Ersetzt den Inhalt atomar und gibt den bisherigen Stand zurück. Mit expected wird nur genau dieser Stand ersetzt.</summary>
    public async Task<(byte[] Previous, string? Copy)> ReplaceFileAsync(string relative, byte[] content, bool keepCopy, byte[]? expected = null, CancellationToken cancellation = default)
    {
        await mutation.WaitAsync(cancellation);
        try
        {
            var path = Resolve(relative);
            if (!File.Exists(path)) throw new FileNotFoundException("Die Datei wurde verschoben oder gelöscht. Bitte die Ansicht aktualisieren.");
            var temporary = Path.Combine(Path.GetDirectoryName(path)!, $".ablagelotse-{Guid.NewGuid():N}.partial");
            try
            {
                await File.WriteAllBytesAsync(temporary, content, cancellation);
                var previous = await File.ReadAllBytesAsync(path, cancellation);
                if (expected != null && !previous.AsSpan().SequenceEqual(expected)) throw new DocumentConflictException();
                string? copy = null;
                if (keepCopy)
                {
                    copy = ArchiveBrowser.Parent(relative) + $"/{Path.GetFileNameWithoutExtension(relative)} (vorheriger Stand {DateTime.Now:yyyy-MM-dd HH-mm-ss}){Path.GetExtension(relative)}";
                    await using var output = new FileStream(Resolve(copy), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    await output.WriteAsync(previous, cancellation);
                }
                cancellation.ThrowIfCancellationRequested();
                File.Replace(temporary, path, null);
                return (previous, copy);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        finally { mutation.Release(); }
    }

    /// <summary>Schreibt eine neue Datei, ohne vorhandene zu überschreiben. Im Archiv sind nur Ablagebereiche erlaubt.</summary>
    public async Task WriteCopyAsync(string destination, byte[] content, CancellationToken cancellation = default)
    {
        destination = Path.GetFullPath(destination);
        AssertNoLinks(destination);
        if (destination.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && !ArchiveAreas.IsArchivePath(Path.GetRelativePath(Root, destination)))
            throw new InvalidDataException("Die Kopie gehört in einen Archivbereich oder einen Ordner außerhalb des Repositorys.");
        await mutation.WaitAsync(cancellation);
        try
        {
            if (File.Exists(destination) || Directory.Exists(destination)) throw new IOException("Am Ziel liegt bereits eine Datei. Bitte einen anderen Namen wählen.");
            var temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".ablagelotse-{Guid.NewGuid():N}.partial");
            try { await File.WriteAllBytesAsync(temporary, content, cancellation); File.Move(temporary, destination); }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        finally { mutation.Release(); }
    }

    /// <summary>Speichert nur, wenn die Datei noch dem geladenen Stand entspricht.</summary>
    public async Task<TextDocument> SaveTextAsync(string relative, TextDocument loaded, string text, CancellationToken cancellation = default)
    {
        await mutation.WaitAsync(cancellation);
        try
        {
            var path = Resolve(relative);
            if (!File.Exists(path)) throw new FileNotFoundException("Die Datei wurde verschoben oder gelöscht. Bitte den Text über „Kopieren“ sichern.");
            var bytes = loaded.Encode(text);
            if (bytes.Length > TextDocument.MaxBytes) throw new InvalidDataException("Der Text ist zum Speichern im Programm zu groß.");
            var temporary = Path.Combine(Path.GetDirectoryName(path)!, $".ablagelotse-{Guid.NewGuid():N}.partial");
            try
            {
                await File.WriteAllBytesAsync(temporary, bytes, cancellation);
                // Unmittelbar vor dem Ersetzen vergleichen, damit fremde Änderungen nicht verloren gehen.
                if (!SHA256.HashData(await File.ReadAllBytesAsync(path, cancellation)).SequenceEqual(loaded.Hash)) throw new DocumentConflictException();
                File.Replace(temporary, path, null);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            return TextDocument.Parse(bytes);
        }
        finally { mutation.Release(); }
    }
}
