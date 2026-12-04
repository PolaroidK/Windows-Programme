using System.Text.Json;

namespace Brieftaube.Core.Delivery;

public sealed record PublishResult(string Target, string Approval, int FileCount, string ReleaseId);

/// <summary>
/// Stellt einen geprüften UserApp-Stand samt Freigabe bereit – gleiches Verhalten wie publish() in
/// Knuddels/project/tools/userapp-publish.cjs: Sperrdatei .freigaben/.&lt;appName&gt;.lock, Konsistenzprüfung des
/// vorhandenen Stands gegen seine Freigabe, Austausch über einen .userapp-*-Arbeitsordner mit Rücksicherung,
/// Freigabe zuletzt. Weil MyChannel Deploy neue Freigaben automatisch hochlädt, ist dieser Schritt die Liveschaltung.
/// </summary>
public static class UserAppPublisher
{
    public const string ApprovalsFolder = ".freigaben";

    /// <param name="candidate">Vorbereiteter, gegen das Manifest geprüfter Uploadstand.</param>
    /// <param name="outputRoot">&lt;Ablage&gt;/Knuddels User Apps.</param>
    /// <param name="manifestBytes">Unveränderte Freigabedatei aus dem Release.</param>
    public static PublishResult Publish(string candidate, string outputRoot, UserAppManifest manifest, byte[] manifestBytes)
    {
        var root = Path.GetFullPath(outputRoot);
        var source = Path.GetFullPath(candidate);
        if (!UserAppPackage.SameFiles(manifest.Files, UserAppPackage.Inventory(source))) throw new UserAppPackageException("Der vorbereitete Stand stimmt nicht mit der Freigabe überein.");
        var app = manifest.AppName;
        NoLinks(source);
        NoLinks(root);
        if (Same(source, root) || SafePaths.IsInside(root, source) || SafePaths.IsInside(source, root)) throw new UserAppPackageException("Buildquelle und Auslieferungsordner müssen getrennt sein.");
        Directory.CreateDirectory(root);
        var approvals = Path.Combine(root, ApprovalsFolder);
        NoLinks(approvals);
        Directory.CreateDirectory(approvals);
        var target = Path.Combine(root, app);
        var approval = Path.Combine(approvals, app + ".json");
        NoLinks(target);
        NoLinks(approval);
        var work = Path.Combine(root, ".userapp-" + Guid.NewGuid().ToString("D") + "-" + Path.GetRandomFileName().Replace(".", string.Empty, StringComparison.Ordinal)[..6]);
        Directory.CreateDirectory(work);
        var stage = Path.Combine(work, "candidate");
        var previous = Path.Combine(work, "previous");
        var oldApproval = Path.Combine(work, "previous-approval.json");
        var newApproval = Path.Combine(work, "approval.json");
        var lockPath = Path.Combine(approvals, "." + app + ".lock");
        FileStream? lockFile = null;
        bool savedApproval = false, savedTarget = false, installed = false, approved = false;
        IReadOnlyList<ManifestFile>? previousManifest = null;
        byte[]? previousBytes = null;
        try
        {
            lockFile = new FileStream(lockPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            if (Directory.Exists(target) != File.Exists(approval)) throw new UserAppPackageException("Vorhandener Uploadstand oder Freigabe ist unvollständig; beide bleiben erhalten.");
            if (Directory.Exists(target))
            {
                previousBytes = File.ReadAllBytes(approval);
                previousManifest = ReadExisting(previousBytes, app);
                if (!UserAppPackage.SameFiles(previousManifest, UserAppPackage.Inventory(target))) throw new UserAppPackageException("Vorhandener Stand entspricht nicht seiner Freigabe und bleibt erhalten.");
            }
            CopyDirectory(source, stage);
            if (!UserAppPackage.SameFiles(manifest.Files, UserAppPackage.Inventory(stage)) || !UserAppPackage.SameFiles(manifest.Files, UserAppPackage.Inventory(source)))
            {
                throw new UserAppPackageException("Der vorbereitete Stand wurde verändert.");
            }
            using (var stream = new FileStream(newApproval, FileMode.CreateNew, FileAccess.Write)) stream.Write(manifestBytes);
            if (previousManifest is not null && (!File.ReadAllBytes(approval).AsSpan().SequenceEqual(previousBytes) || !UserAppPackage.SameFiles(previousManifest, UserAppPackage.Inventory(target))))
            {
                throw new UserAppPackageException("Die bisherige Auslieferung wurde während der Vorbereitung verändert und bleibt erhalten.");
            }
            if (File.Exists(approval)) { File.Move(approval, oldApproval); savedApproval = true; }
            if (Directory.Exists(target)) { Directory.Move(target, previous); savedTarget = true; }
            Directory.Move(stage, target);
            installed = true;
            if (!UserAppPackage.SameFiles(manifest.Files, UserAppPackage.Inventory(target))) throw new UserAppPackageException("Der bereitgestellte Stand stimmt nicht mit der Freigabe überein.");
            File.Move(newApproval, approval);
            approved = true;
            return new PublishResult(target, approval, manifest.Files.Count, manifest.ReleaseId);
        }
        catch
        {
            if (installed && !approved && Directory.Exists(target)) Directory.Move(target, stage);
            if (savedTarget && !Directory.Exists(target)) Directory.Move(previous, target);
            if (savedApproval && !File.Exists(approval)) File.Move(oldApproval, approval);
            throw;
        }
        finally
        {
            if (lockFile is not null)
            {
                lockFile.Dispose();
                File.Delete(lockPath);
            }
            // Bei einem fehlgeschlagenen Rückbau bleiben Sicherungen zur Wiederherstellung erhalten.
            if ((!Directory.Exists(previous) && !File.Exists(oldApproval)) || approved) RemoveWork(work, root);
        }
    }

    /// <summary>Vorhandene Freigabe lesen; Identität und Dateiliste wie in userapp-publish.cjs.</summary>
    public static IReadOnlyList<ManifestFile> ReadExisting(byte[] bytes, string app)
    {
        var span = bytes.AsSpan();
        if (span.StartsWith("﻿"u8)) span = span[3..];
        try
        {
            using var document = JsonDocument.Parse(span.ToArray());
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("schemaVersion", out var schema) || schema.ValueKind != JsonValueKind.Number || schema.GetDouble() != 1
                || !root.TryGetProperty("appName", out var name) || name.ValueKind != JsonValueKind.String || name.GetString() != app
                || !root.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array)
            {
                throw new UserAppPackageException("Vorhandene Freigabe hat eine unbekannte Identität.");
            }
            return UserAppPackage.Sorted(files.EnumerateArray().Select(file => new ManifestFile(
                file.GetProperty("path").GetString() ?? string.Empty,
                file.GetProperty("size").GetInt64(),
                (file.GetProperty("sha256").GetString() ?? string.Empty).ToLowerInvariant())));
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new UserAppPackageException("Vorhandene Freigabe ist unlesbar und bleibt erhalten.");
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
        }
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, Path.Combine(destination, Path.GetRelativePath(source, file)), overwrite: false);
        }
    }

    // Löscht ausschließlich den eigenen Arbeitsordner .userapp-* direkt im Auslieferungsordner.
    private static void RemoveWork(string work, string root)
    {
        var resolved = Path.GetFullPath(work);
        if (!Same(Path.GetDirectoryName(resolved)!, root) || !Path.GetFileName(resolved).StartsWith(".userapp-", StringComparison.Ordinal))
        {
            throw new UserAppPackageException("Löschziel liegt außerhalb des eigenen Arbeitsordners.");
        }
        if (!Directory.Exists(resolved)) return;
        NoLinks(resolved);
        Directory.Delete(resolved, recursive: true);
    }

    private static void NoLinks(string path)
    {
        for (var current = Path.GetFullPath(path); ; current = Path.GetDirectoryName(current)!)
        {
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (info.Exists && info.LinkTarget is not null) throw new UserAppPackageException("Verknüpfte Auslieferungsziele sind nicht erlaubt.");
            if (Path.GetDirectoryName(current) is null) break;
        }
    }

    private static bool Same(string left, string right) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)), StringComparison.OrdinalIgnoreCase);
}
