using Microsoft.Win32;
using System.IO;
using System.Text.RegularExpressions;
using UpdateChecker.Models;

namespace UpdateChecker.Services;

public sealed class ComparisonService
{
    private readonly Func<IReadOnlyList<InstalledInfo>> _readInstalled;
    public ComparisonService() : this(ReadInstalledApps) { }
    internal ComparisonService(Func<IReadOnlyList<InstalledInfo>> readInstalled) => _readInstalled = readInstalled;
    private static readonly Regex AndroidFilename = new(@"^(?<name>.+?)[_ ]v?(?<version>\d+(?:\.\d+)*)[_ ](?<variant>APP|WATCH)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex VersionInName = new(@"\d+(?:\.\d+)+", RegexOptions.Compiled);
    public IReadOnlyList<UpdateEntry> CompareWindows(IReadOnlyList<SolvexWindowsApp> storeApps, string publisherId)
    {
        var filter = publisherId.Trim();
        var catalog = storeApps.Where(x => string.IsNullOrWhiteSpace(filter) || string.IsNullOrWhiteSpace(x.PublisherId) || x.PublisherId.Equals(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        var installed = _readInstalled().Where(x => string.IsNullOrWhiteSpace(filter) || x.Publisher.Equals(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        var rows = new List<UpdateEntry>();
        foreach (var app in catalog.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var key = Key(app.Name);
            var matches = installed.Where(x => Key(x.Name) == key).ToList();
            if (matches.Count == 0)
                matches = installed.Where(x => Similar(Key(x.Name), key)).ToList();
            var local = matches.Count == 1 ? matches[0] : matches
                .OrderByDescending(x => x.Version, VersionService.Comparer).FirstOrDefault();
            if (local is null)
            {
                rows.Add(new UpdateEntry { Platform = "Windows", Name = app.Name, AvailableVersion = app.Version ?? "", Status = "Nicht installiert", Detail = app.FileName, StoreUrl = app.ArchiveUrl });
                continue;
            }
            var compare = VersionService.Compare(app.Version, local.Version);
            var status = compare is null ? "Version unbekannt" : compare > 0 ? "Update verfügbar" : compare < 0 ? "Lokal neuer" : "Aktuell";
            rows.Add(new UpdateEntry { Platform = "Windows", Name = app.Name, InstalledVersion = local.Version, AvailableVersion = app.Version ?? "", Status = status, Detail = app.FileName, StoreUrl = app.ArchiveUrl });
        }
        return rows.OrderBy(x => StatusRank(x.Status)).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public IReadOnlyList<UpdateEntry> CompareAndroid(string folder, IReadOnlyList<SolvexApp> storeApps, string publisherId)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) throw new DirectoryNotFoundException("Bitte wähle einen vorhandenen Android-Ordner aus.");
        var filter = publisherId.Trim();
        var store = storeApps.Where(x => string.IsNullOrWhiteSpace(filter) || x.PublisherId.Equals(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        var local = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => Path.GetExtension(f).Equals(".apk", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(f).Equals(".aab", StringComparison.OrdinalIgnoreCase))
            .Select(ToAndroid).ToList();
        var rows = new List<UpdateEntry>();
        var matched = new HashSet<(SolvexApp App, string Variant)>();
        foreach (var group in local.GroupBy(x => (x.Package?.ToLowerInvariant() ?? Key(x.Name), x.Variant)))
        {
            var newest = group.OrderByDescending(x => x.Version, VersionService.Comparer).First();
            var candidates = !string.IsNullOrWhiteSpace(newest.Package)
                ? store.Where(x => (newest.Variant == "WATCH" ? x.WatchId ?? x.Id : x.Id).Equals(newest.Package, StringComparison.OrdinalIgnoreCase)).ToList()
                : store.Where(x => Key(x.Name) == Key(newest.Name) || Key(x.Id) == Key(newest.Name)).ToList();
            if (candidates.Count == 0 && string.IsNullOrWhiteSpace(newest.Package))
                candidates = store.Where(x => Similar(Key(x.Name), Key(newest.Name)) || Similar(Key(x.Id), Key(newest.Name))).ToList();
            var remote = candidates.Count == 1 ? candidates[0] : null;
            if (remote is null)
            {
                rows.Add(new UpdateEntry { Platform = "Android", Name = newest.Name, Variant = newest.Variant, InstalledVersion = newest.Version ?? "", Status = "Nicht im Solvex Store", Detail = Path.GetFileName(newest.Path), SourcePath = newest.Path });
                continue;
            }
            matched.Add((remote, newest.Variant));
            var storeVersion = newest.Variant == "WATCH" ? remote.WatchVersion : remote.Version;
            var comparison = VersionService.Compare(newest.Version, storeVersion);
            var status = comparison is null ? "Version unbekannt" : comparison < 0 ? "Update verfügbar" : comparison > 0 ? "Lokal neuer" : "Aktuell";
            rows.Add(new UpdateEntry { Platform = "Android", Name = remote.Name, Variant = newest.Variant, InstalledVersion = newest.Version ?? "", AvailableVersion = storeVersion ?? "", Status = status, Detail = remote.Developer, SourcePath = newest.Path, StoreUrl = remote.Url });
        }
        foreach (var app in store)
        foreach (var variant in string.IsNullOrWhiteSpace(app.WatchVersion) ? new[] { "APP" } : new[] { "APP", "WATCH" })
            if (!matched.Contains((app, variant)))
                rows.Add(new UpdateEntry { Platform = "Android", Name = app.Name, Variant = variant, AvailableVersion = (variant == "WATCH" ? app.WatchVersion : app.Version) ?? "", Status = "Datei fehlt", Detail = app.Developer, StoreUrl = app.Url });
        return rows.OrderBy(x => StatusRank(x.Status)).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static int StatusRank(string value) => value switch { "Update verfügbar" => 0, "Installationsdatei fehlt" or "Datei fehlt" => 1, "Nicht im Solvex Store" => 2, _ => 3 };

    private static List<InstalledInfo> ReadInstalledApps()
    {
        var apps = new List<InstalledInfo>();
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var key = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (key is null) continue;
                foreach (var childName in key.GetSubKeyNames())
                {
                    try
                    {
                        using var child = key.OpenSubKey(childName);
                        var name = child?.GetValue("DisplayName") as string;
                        if (string.IsNullOrWhiteSpace(name) || Convert.ToInt32(child?.GetValue("SystemComponent") ?? 0) == 1) continue;
                        apps.Add(new InstalledInfo(name.Trim(), child?.GetValue("DisplayVersion") as string ?? "", child?.GetValue("Publisher") as string ?? "", child?.GetValue("UninstallString") as string ?? ""));
                    }
                    catch { }
                }
            }
            catch { }
        }
        return apps.GroupBy(x => Key(x.Name)).Select(g => g.OrderByDescending(x => x.Version, VersionService.Comparer).First()).ToList();
    }

    private static AndroidInfo ToAndroid(string path)
    {
        var file = Path.GetFileNameWithoutExtension(path);
        var match = AndroidFilename.Match(file);
        string name, variant, version;
        if (match.Success)
        {
            name = match.Groups["name"].Value.Trim();
            version = match.Groups["version"].Value;
            variant = match.Groups["variant"].Value.ToUpperInvariant();
        }
        else
        {
            var parent = new DirectoryInfo(Path.GetDirectoryName(path)!);
            variant = parent.Name.Equals("WATCH", StringComparison.OrdinalIgnoreCase) ? "WATCH" : "APP";
            name = parent.Name.Equals("APP", StringComparison.OrdinalIgnoreCase) || parent.Name.Equals("WATCH", StringComparison.OrdinalIgnoreCase) ? parent.Parent?.Name ?? file : parent.Name;
            version = VersionInName.Match(file).Value;
        }
        string? package = null;
        try
        {
            var manifest = AndroidManifestReader.Read(path);
            package = manifest.Package;
            if (!string.IsNullOrWhiteSpace(manifest.Version)) version = manifest.Version;
        }
        catch { }
        return new AndroidInfo(name, version, variant, path, package);
    }

    private static bool Similar(string left, string right) => left.Length > 3 && right.Length > 3 && (left.EndsWith(right, StringComparison.Ordinal) || right.EndsWith(left, StringComparison.Ordinal));
    private static string Key(string value) => Regex.Replace(value.ToLowerInvariant(), "[^a-z0-9]", "");
    internal sealed record InstalledInfo(string Name, string Version, string Publisher, string UninstallString);
    private sealed record AndroidInfo(string Name, string? Version, string Variant, string Path, string? Package);
}
