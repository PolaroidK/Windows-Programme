using System.IO;

namespace MDReadEdit;

internal enum LinkAction { Block, Document, Browser, PassiveFile }

internal static class DocumentLinks
{
    internal static bool IsNetworkPath(string path) => path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal);

    internal static LinkAction Classify(Uri uri, bool userInitiated)
    {
        if (!userInitiated) return LinkAction.Block;
        if (uri.Scheme is "https" or "http" or "mailto") return LinkAction.Browser;
        if (!uri.IsFile || IsNetworkPath(uri.LocalPath)) return LinkAction.Block;
        // NTFS-Datenströme dürfen keine ausführbare Datei als Bild tarnen.
        if (uri.LocalPath.Length > 2 && uri.LocalPath[2..].Contains(':')) return LinkAction.Block;
        return Path.GetExtension(uri.LocalPath).ToLowerInvariant() switch
        {
            ".md" or ".markdown" or ".mdown" or ".mkd" or ".json" or ".txt" => LinkAction.Document,
            ".pdf" or ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp" or ".ico" => LinkAction.PassiveFile,
            _ => LinkAction.Block
        };
    }
}
