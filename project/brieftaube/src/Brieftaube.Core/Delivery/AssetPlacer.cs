using System.Security.Cryptography;
using Brieftaube.Core.GitHub;
using Brieftaube.Core.Storage;

namespace Brieftaube.Core.Delivery;

public enum PlaceResult
{
    /// <summary>Gleiche Datei lag bereits vor; nichts geladen.</summary>
    AlreadyPresent,
    Placed,
    /// <summary>Eine Datei eines älteren Releases desselben Produkts wurde durch die neue ersetzt.</summary>
    Replaced,
    /// <summary>Am Ziel liegt eine abweichende Datei; sie bleibt unverändert.</summary>
    Conflict,
    /// <summary>GitHub nennt keine SHA-256-Prüfsumme; ohne sie wird nichts abgelegt.</summary>
    DigestMissing,
}

public sealed class DigestMismatchException(string fileName)
    : Exception($"Die geladene Datei {fileName} stimmt nicht mit der GitHub-Prüfsumme überein und wurde verworfen.");

/// <summary>
/// Bytegleiche, atomare Ablage einer Release-Datei: Prüfung gegen den GitHub-Digest vor dem Ablegen, vorhandene gleiche
/// Dateien ohne erneuten Download. Eine abweichende Datei wird nur ersetzt, wenn sie bytegleich zu einer Datei eines
/// älteren Releases desselben Produkts ist (<c>replaceable</c>); jede andere abweichende Datei bleibt unverändert.
/// </summary>
public sealed class AssetPlacer(GitHubApi api, ILog log)
{
    /// <summary>Endung der versteckten Teildateien während eines Downloads.</summary>
    public const string PartialSuffix = ".rs-teil";

    public async Task<PlaceResult> PlaceAsync(GitHubAsset asset, string destination, CancellationToken cancellationToken,
        IReadOnlySet<string>? replaceable = null)
    {
        var expected = asset.Sha256;
        if (expected is null) return PlaceResult.DigestMissing;
        var directory = Path.GetDirectoryName(destination) ?? throw new ArgumentException("Ungültiges Ziel.", nameof(destination));
        SafePaths.EnsureNoLinks(directory);
        var outdated = false;
        if (File.Exists(destination))
        {
            var present = await Sha256Async(destination, cancellationToken).ConfigureAwait(false);
            if (present == expected) return PlaceResult.AlreadyPresent;
            if (replaceable is null || !replaceable.Contains(present)) return PlaceResult.Conflict;
            outdated = true;
        }

        Directory.CreateDirectory(directory);
        RemoveStalePartials(directory);
        var partial = Path.Combine(directory, $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}{PartialSuffix}");
        try
        {
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                await using (var file = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.Asynchronous))
                {
                    File.SetAttributes(partial, FileAttributes.Hidden);
                    await using var hashing = new HashingStream(file, hash);
                    await api.DownloadAssetAsync(asset, hashing, cancellationToken).ConfigureAwait(false);
                    await file.FlushAsync(cancellationToken).ConfigureAwait(false);
                    file.Flush(true);
                    if (file.Length != asset.Size) throw new DigestMismatchException(asset.Name);
                }
                if (Convert.ToHexStringLower(hash.GetHashAndReset()) != expected) throw new DigestMismatchException(asset.Name);
            }
            File.SetAttributes(partial, FileAttributes.Normal);
            // Ersetzt wird nur, wenn am Ziel noch immer die veraltete Release-Datei liegt.
            var current = outdated && File.Exists(destination) ? await Sha256Async(destination, cancellationToken).ConfigureAwait(false) : null;
            if (current is not null)
            {
                if (current == expected) return PlaceResult.AlreadyPresent;
                if (!replaceable!.Contains(current)) return PlaceResult.Conflict;
                File.Move(partial, destination, overwrite: true);
                log.Info($"Veraltete Datei ersetzt: {destination}");
                return PlaceResult.Replaced;
            }
            try
            {
                File.Move(partial, destination, overwrite: false);
            }
            catch (IOException) when (File.Exists(destination))
            {
                // Zwischenzeitlich entstanden: nur eine gleiche Datei gilt als vorhanden.
                return await Sha256Async(destination, cancellationToken).ConfigureAwait(false) == expected ? PlaceResult.AlreadyPresent : PlaceResult.Conflict;
            }
            log.Info($"Abgelegt: {destination}");
            return PlaceResult.Placed;
        }
        finally
        {
            if (File.Exists(partial))
            {
                File.SetAttributes(partial, FileAttributes.Normal);
                File.Delete(partial);
            }
        }
    }

    public static async Task<string> Sha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Halbe Downloads eines abgebrochenen Laufs werden verworfen, nie übernommen.</summary>
    private void RemoveStalePartials(string directory)
    {
        foreach (var stale in Directory.EnumerateFiles(directory, "*" + PartialSuffix))
        {
            try
            {
                File.SetAttributes(stale, FileAttributes.Normal);
                File.Delete(stale);
                log.Info($"Unvollständigen Download verworfen: {stale}");
            }
            catch (IOException exception)
            {
                log.Warn($"Unvollständiger Download noch in Benutzung: {stale} ({exception.Message})");
            }
        }
    }

    private sealed class HashingStream(Stream inner, IncrementalHash hash) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            hash.AppendData(buffer, offset, count);
            inner.Write(buffer, offset, count);
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            hash.AppendData(buffer.Span);
            await inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        // Der innere Strom gehört dem Aufrufer.
        protected override void Dispose(bool disposing) { }
        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

public static class SafePaths
{
    /// <summary>Weder das Ziel noch ein übergeordneter Ordner darf eine Verknüpfung (Symlink, Junction) sein.</summary>
    public static void EnsureNoLinks(string path)
    {
        for (var current = new DirectoryInfo(Path.GetFullPath(path)); current is not null; current = current.Parent)
        {
            if (current.Exists && current.LinkTarget is not null) throw new IOException($"Verknüpfte Ablageorte sind nicht erlaubt: {current.FullName}");
        }
    }

    /// <summary>Ob <paramref name="child"/> innerhalb von <paramref name="parent"/> liegt.</summary>
    public static bool IsInside(string parent, string child)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(child).StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }
}
