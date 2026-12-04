using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Brieftaube.Core.Catalog;

namespace Brieftaube.Core.Delivery;

public sealed record ManifestFile(string Path, long Size, string Sha256);

/// <summary>
/// Freigabemanifest einer Knuddels-UserApp (schemaVersion 1) im Format von createManifest aus
/// Knuddels/project/tools/userapp-inventory.cjs; MyChannel Deploy liest es aus .freigaben/&lt;appName&gt;.json.
/// </summary>
public sealed record UserAppManifest(string AppName, string AppVersion, long BuildNumber, string ReleaseId, IReadOnlyList<ManifestFile> Files)
{
    public int[] VersionParts => AppVersion.Split('.').Select(int.Parse).ToArray();
}

public sealed class UserAppPackageException(string message) : Exception(message);

public static partial class UserAppPackage
{
    private static readonly string[] TopLevel = ["schemaVersion", "appName", "appVersion", "buildNumber", "releaseId", "files"];
    private static readonly string[] FileFields = ["path", "size", "sha256"];

    /// <summary>Strenge Prüfung wie MyChannel Deploy: Pflichtfelder, keine doppelten oder fremden Felder, sichere eindeutige Pfade.</summary>
    public static UserAppManifest ParseManifest(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith("﻿"u8)) bytes = bytes[3..];
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        }
        catch (JsonException)
        {
            throw new UserAppPackageException("Die Freigabe ist kein gültiges JSON.");
        }
        using (document)
        {
            var root = document.RootElement;
            RequireExactFields(root, TopLevel, "Freigabe");
            if (root.GetProperty("schemaVersion") is not { ValueKind: JsonValueKind.Number } schema || !schema.TryGetInt32(out var version) || version != 1)
            {
                throw new UserAppPackageException("Die Freigabe hat eine unbekannte Schemaversion.");
            }
            var appName = String(root, "appName");
            if (ProductNaming.ToFolderName(appName) != appName || appName.StartsWith('.')) throw new UserAppPackageException("Der Appname der Freigabe ist als Ordnername unzulässig.");
            var appVersion = String(root, "appVersion");
            if (!AppVersionPattern().IsMatch(appVersion)) throw new UserAppPackageException("Die App-Version der Freigabe ist ungültig.");
            if (root.GetProperty("buildNumber") is not { ValueKind: JsonValueKind.Number } build || !build.TryGetInt64(out var buildNumber) || buildNumber < 1 || buildNumber > (1L << 53) - 1)
            {
                throw new UserAppPackageException("Die Buildnummer der Freigabe ist ungültig.");
            }
            var releaseId = String(root, "releaseId");
            if (root.GetProperty("files") is not { ValueKind: JsonValueKind.Array } list) throw new UserAppPackageException("Die Dateiliste der Freigabe fehlt.");
            var files = new List<ManifestFile>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in list.EnumerateArray())
            {
                RequireExactFields(item, FileFields, "Dateieintrag");
                var path = String(item, "path");
                ValidateRelativePath(path);
                if (!seen.Add(path.ToLowerInvariant())) throw new UserAppPackageException("Die Freigabe enthält doppelte Pfade.");
                if (item.GetProperty("size") is not { ValueKind: JsonValueKind.Number } size || !size.TryGetInt64(out var length) || length < 0)
                {
                    throw new UserAppPackageException("Eine Dateigröße der Freigabe ist ungültig.");
                }
                var sha = String(item, "sha256");
                if (!Sha256Pattern().IsMatch(sha)) throw new UserAppPackageException("Eine Prüfsumme der Freigabe ist ungültig.");
                files.Add(new ManifestFile(path, length, sha.ToLowerInvariant()));
            }
            if (files.Count == 0) throw new UserAppPackageException("Eine leere Freigabe ist unzulässig.");
            return new UserAppManifest(appName, appVersion, buildNumber, releaseId, Sorted(files));
        }
    }

    public static IReadOnlyList<ManifestFile> Sorted(IEnumerable<ManifestFile> files) =>
        files.OrderBy(file => file.Path, StringComparer.Ordinal).ToList();

    public static bool SameFiles(IReadOnlyList<ManifestFile> left, IReadOnlyList<ManifestFile> right) =>
        left.Count == right.Count && left.Zip(right).All(pair => pair.First == pair.Second);

    /// <summary>
    /// Dateiinventar eines Uploadstands wie inventory() in userapp-inventory.cjs: keine Verknüpfungen (auch nicht
    /// darüber), gültige Namen, keine doppelten Namen ohne Rücksicht auf Groß-/Kleinschreibung, nicht leer.
    /// </summary>
    public static IReadOnlyList<ManifestFile> Inventory(string root)
    {
        var baseDirectory = new DirectoryInfo(System.IO.Path.GetFullPath(root));
        for (var current = baseDirectory; current is not null; current = current.Parent)
        {
            if (current.Exists && current.LinkTarget is not null) throw new UserAppPackageException("Verknüpfte Uploadpfade sind nicht erlaubt.");
        }
        if (!baseDirectory.Exists) throw new UserAppPackageException("Der Uploadstand ist kein Verzeichnis.");
        var files = new List<ManifestFile>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        Visit(baseDirectory, []);
        if (files.Count == 0) throw new UserAppPackageException("Ein leerer Uploadstand kann nicht freigegeben werden.");
        return Sorted(files);

        void Visit(DirectoryInfo directory, string[] parts)
        {
            foreach (var entry in directory.EnumerateFileSystemInfos())
            {
                if (!IsValidName(entry.Name)) throw new UserAppPackageException("Der Uploadstand enthält einen ungültigen Dateinamen.");
                string[] path = [.. parts, entry.Name];
                if (entry.LinkTarget is not null) throw new UserAppPackageException("Der Uploadstand enthält eine Verknüpfung.");
                if (entry is DirectoryInfo child)
                {
                    Visit(child, path);
                    continue;
                }
                if (entry is not FileInfo file) throw new UserAppPackageException("Der Uploadstand enthält einen unzulässigen Eintrag.");
                var relative = string.Join('/', path);
                if (!names.Add(relative.ToLowerInvariant())) throw new UserAppPackageException("Der Uploadstand enthält doppelte Dateinamen.");
                var before = (file.Length, file.LastWriteTimeUtc);
                string sha;
                long read;
                using (var stream = file.OpenRead())
                {
                    sha = Convert.ToHexStringLower(SHA256.HashData(stream));
                    read = stream.Position;
                }
                file.Refresh();
                if (!file.Exists || file.LinkTarget is not null || (file.Length, file.LastWriteTimeUtc) != before || read != before.Length)
                {
                    throw new UserAppPackageException("Der Uploadstand wurde während der Inventarisierung verändert.");
                }
                files.Add(new ManifestFile(relative, read, sha));
            }
        }
    }

    /// <summary>
    /// Entpackt das Paket nur, wenn es genau die Dateien des Manifests enthält: keine zusätzlichen Dateien,
    /// keine Pfade außerhalb, keine Verknüpfungen, gleiche Größen und Prüfsummen.
    /// </summary>
    public static void ExtractVerified(string zipPath, string target, UserAppManifest manifest)
    {
        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any()) throw new UserAppPackageException("Das Entpackziel ist nicht leer.");
        Directory.CreateDirectory(target);
        var expected = manifest.Files.ToDictionary(file => file.Path, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName;
            if (name.Contains('\\')) throw new UserAppPackageException("Das Paket enthält einen unzulässigen Pfad.");
            const int unixTypeMask = 0xF000, unixSymlink = 0xA000;
            if (((entry.ExternalAttributes >> 16) & unixTypeMask) == unixSymlink) throw new UserAppPackageException("Das Paket enthält eine Verknüpfung.");
            if (name.EndsWith('/'))
            {
                ValidateRelativePath(name.TrimEnd('/'));
                Directory.CreateDirectory(Resolve(target, name.TrimEnd('/')));
                continue;
            }
            ValidateRelativePath(name);
            if (!expected.TryGetValue(name, out var file)) throw new UserAppPackageException($"Das Paket enthält eine zusätzliche Datei: {name}");
            if (!seen.Add(name)) throw new UserAppPackageException("Das Paket enthält doppelte Dateinamen.");
            if (entry.Length != file.Size) throw new UserAppPackageException($"Größe von {name} weicht von der Freigabe ab.");
            var destination = Resolve(target, name);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(destination)!);
            using (var source = entry.Open())
            using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write))
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[1 << 16];
                long total = 0;
                int count;
                while ((count = source.Read(buffer)) > 0)
                {
                    total += count;
                    if (total > file.Size) throw new UserAppPackageException($"{name} ist größer als in der Freigabe.");
                    hash.AppendData(buffer, 0, count);
                    output.Write(buffer, 0, count);
                }
                if (total != file.Size || Convert.ToHexStringLower(hash.GetHashAndReset()) != file.Sha256)
                {
                    throw new UserAppPackageException($"{name} stimmt nicht mit der Freigabe überein.");
                }
            }
        }
        if (seen.Count != expected.Count) throw new UserAppPackageException("Im Paket fehlen Dateien der Freigabe.");
        if (!SameFiles(manifest.Files, Inventory(target))) throw new UserAppPackageException("Der entpackte Stand stimmt nicht mit der Freigabe überein.");
    }

    internal static void ValidateRelativePath(string path)
    {
        if (path.Length == 0 || path.StartsWith('/') || path.Contains('\\') || path.Contains(':')) throw new UserAppPackageException("Die Freigabe enthält einen unsicheren Pfad.");
        foreach (var part in path.Split('/'))
        {
            if (!IsValidName(part)) throw new UserAppPackageException("Die Freigabe enthält einen unsicheren Pfad.");
        }
    }

    // Wie userapp-inventory.cjs: nicht leer, nicht . oder .., keine Trenner oder Doppelpunkte, kein Punkt oder Leerzeichen am Ende.
    private static bool IsValidName(string name) =>
        name.Trim().Length > 0 && name is not "." and not ".." && name.IndexOfAny(['\\', '/', ':']) < 0 && !name.EndsWith('.') && !name.EndsWith(' ')
        && !name.Any(char.IsControl);

    private static string Resolve(string target, string relative)
    {
        var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(target, relative.Replace('/', System.IO.Path.DirectorySeparatorChar)));
        if (!SafePaths.IsInside(target, path)) throw new UserAppPackageException("Das Paket enthält einen Pfad außerhalb des Ziels.");
        return path;
    }

    private static void RequireExactFields(JsonElement element, string[] fields, string what)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new UserAppPackageException($"{what} ist kein Objekt.");
        var names = element.EnumerateObject().Select(property => property.Name).ToList();
        if (names.Count != names.Distinct(StringComparer.Ordinal).Count()) throw new UserAppPackageException($"{what} enthält doppelte Felder.");
        if (names.Count != fields.Length || fields.Any(field => !names.Contains(field, StringComparer.Ordinal)))
        {
            throw new UserAppPackageException($"{what} hat nicht genau die Felder {string.Join(", ", fields)}.");
        }
    }

    private static string String(JsonElement element, string name) =>
        element.GetProperty(name) is { ValueKind: JsonValueKind.String } value && value.GetString() is { } text && text.Trim().Length > 0
            ? text : throw new UserAppPackageException($"Feld {name} der Freigabe ist ungültig.");

    internal static string Describe(UserAppManifest manifest) =>
        new StringBuilder().Append(manifest.AppName).Append(' ').Append(manifest.AppVersion).Append(" (Build ").Append(manifest.BuildNumber).Append(')').ToString();

    [GeneratedRegex(@"^[0-9]{1,9}\.[0-9]{1,9}(?:\.[0-9]{1,9})?$")]
    private static partial Regex AppVersionPattern();

    [GeneratedRegex("^[0-9a-fA-F]{64}$")]
    private static partial Regex Sha256Pattern();
}
