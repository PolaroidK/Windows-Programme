using System.Text.Json;
using System.Xml.Linq;
using Brieftaube.Core.Catalog;
using Brieftaube.Core.GitHub;
using Brieftaube.Core.Storage;

namespace Brieftaube.Core.Delivery;

/// <summary>Release ohne Dateien, etwa ältere UserApp-Releases: nichts raten, lokal bereitstellen.</summary>
public sealed class NoAssetsStrategy : IDeliveryStrategy
{
    public string Name => "Ohne Dateien";
    public bool Matches(ReleaseCandidate candidate) => candidate.Release.Assets.Count == 0;

    public Task<DeliveryOutcome> DeliverAsync(DeliveryContext context, ReleaseCandidate candidate, CancellationToken cancellationToken)
    {
        var hints = new List<string>(candidate.Hints);
        var name = ProductNames.Resolve(candidate, null, hints);
        return Task.FromResult(new DeliveryOutcome(name, "–", null, OutcomeState.NoFiles,
            "Release ohne Dateien – lokal bereitstellen", hints, [], context.PreviousStoredVersion));
    }
}

/// <summary>
/// Einzelne Release-Dateien: Art nach <see cref="DeliveryKinds.FileRules"/>, Ablage unter &lt;Art&gt;/&lt;Produkt&gt;;
/// Android-Pakete im Unterordner aus signing/release.json des getaggten Stands (apks[].art). Eigene, seit dem Ablegen
/// unveränderte Dateien älterer Versionen (Ablagebuch) werden ersetzt beziehungsweise nach vollständiger Ablage entfernt.
/// </summary>
public sealed class FileDeliveryStrategy : IDeliveryStrategy
{
    public string Name => "Dateien";
    public bool Matches(ReleaseCandidate candidate) => candidate.Release.Assets.Count > 0;

    public async Task<DeliveryOutcome> DeliverAsync(DeliveryContext context, ReleaseCandidate candidate, CancellationToken cancellationToken)
    {
        var hints = new List<string>(candidate.Hints);
        var deliverables = new List<(GitHubAsset Asset, FileKind Kind)>();
        foreach (var asset in candidate.Release.Assets)
        {
            var kind = DeliveryKinds.Classify(asset.Name);
            if (!ProductNaming.IsSafeFileName(asset.Name))
            {
                hints.Add($"Unzulässiger Dateiname „{asset.Name}“ – nicht abgelegt.");
                continue;
            }
            if (kind.Role == FileRole.Ignored)
            {
                hints.Add($"Nicht abgelegt ({kind.Description}): {asset.Name}");
                continue;
            }
            if (!kind.Known) hints.Add($"Dateiart von „{asset.Name}“ ist nicht zugeordnet; abgelegt unter „{DeliveryKinds.Other}“.");
            deliverables.Add((asset, kind));
        }
        if (deliverables.Count == 0)
        {
            var only = ProductNames.Resolve(candidate, null, hints);
            return new DeliveryOutcome(only, "–", null, OutcomeState.Warning, "Keine ablegbare Datei im Release", hints, [], context.PreviousStoredVersion);
        }

        var kinds = deliverables.Select(item => item.Kind.Kind).Distinct().ToList();
        var standard = kinds.Contains(DeliveryKinds.Android)
            ? await AndroidRelease.ReadAsync(context, candidate, cancellationToken).ConfigureAwait(false)
            : null;
        var windowsProduct = kinds.Contains(DeliveryKinds.Windows)
            ? WindowsProduct(await context.ReadStandardFileAsync(candidate, "Directory.Build.props", cancellationToken).ConfigureAwait(false))
            : null;
        var product = ProductNames.Resolve(candidate, standard?.Product ?? windowsProduct, hints);
        if (kinds.Contains(DeliveryKinds.Android) && standard is null)
        {
            hints.Add("signing/release.json fehlt am Tag; Android-Pakete liegen ohne Zuordnung im Unterordner „App“.");
        }

        // Ersetzbar sind Dateien älterer Releases auf GitHub und eigene, im Ablagebuch verzeichnete Dateien dieses Produkts.
        var own = context.Ledger.FilesOf(candidate.Key);
        var replaceable = new HashSet<string>(candidate.OlderDigests ?? new HashSet<string>(), StringComparer.Ordinal);
        replaceable.UnionWith(own.Select(file => file.Sha256));
        var results = new List<(string Path, PlaceResult Result)>();
        var current = new List<PlacedFile>();
        foreach (var (asset, kind) in deliverables)
        {
            var folder = Path.Combine(context.ReleaseRoot, kind.Kind, product);
            if (kind.Kind == DeliveryKinds.Android)
            {
                var art = standard?.ArtFor(asset.Name, candidate.DisplayVersion);
                if (standard is not null && art is null) hints.Add($"{asset.Name} steht nicht in signing/release.json; Unterordner „App“ angenommen.");
                folder = Path.Combine(folder, ProductNaming.ToFolderName(art) ?? "App");
            }
            var destination = Path.Combine(folder, asset.Name);
            if (!SafePaths.IsInside(context.ReleaseRoot, destination)) throw new IOException("Ablageziel außerhalb des Ablageorts.");
            var result = await context.Placer.PlaceAsync(asset, destination, cancellationToken, replaceable).ConfigureAwait(false);
            results.Add((destination, result));
            if (result is PlaceResult.Placed or PlaceResult.Replaced or PlaceResult.AlreadyPresent)
                current.Add(new PlacedFile(Path.GetFullPath(destination), asset.Sha256!, candidate.DisplayVersion));
        }

        var display = string.Join(", ", kinds);
        var root = Path.Combine(context.ReleaseRoot, kinds[0], product);
        var placed = results.Where(item => item.Result is PlaceResult.Placed or PlaceResult.Replaced).Select(item => item.Path).ToList();
        var conflicts = results.Where(item => item.Result == PlaceResult.Conflict).Select(item => Path.GetFileName(item.Path)).ToList();
        var missing = results.Where(item => item.Result == PlaceResult.DigestMissing).Select(item => Path.GetFileName(item.Path)).ToList();
        var complete = conflicts.Count == 0 && missing.Count == 0;
        var stored = complete ? candidate.DisplayVersion : context.PreviousStoredVersion;
        var removed = new List<string>();
        if (complete)
        {
            // Erst nach vollständiger Ablage: eigene Dateien älterer Versionen entfernen, die nicht mehr zum Release gehören.
            var kept = current.Select(file => file.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var old in own.Where(file => !kept.Contains(file.Path)))
            {
                if (await RemoveIfUnchangedAsync(context, old, hints, cancellationToken).ConfigureAwait(false)) removed.Add(Path.GetFileName(old.Path));
            }
            context.Ledger.Set(candidate.Key, current);
        }
        else
        {
            // Unvollständig: ältere Einträge bleiben verzeichnet, damit ein späterer Lauf sie noch aufräumen kann.
            context.Ledger.Set(candidate.Key, [.. own, .. current]);
        }
        var removedText = removed.Count > 0 ? $"; ältere Fassung entfernt: {string.Join(", ", removed)}" : string.Empty;
        if (conflicts.Count > 0)
        {
            return new DeliveryOutcome(product, display, root, OutcomeState.Conflict,
                $"Abweichende Datei vorhanden, nicht überschrieben: {string.Join(", ", conflicts)}", hints, placed, stored);
        }
        if (missing.Count > 0)
        {
            return new DeliveryOutcome(product, display, root, OutcomeState.Warning,
                $"GitHub nennt keine Prüfsumme, nicht abgelegt: {string.Join(", ", missing)}", hints, placed, stored);
        }
        return placed.Count > 0
            ? new DeliveryOutcome(product, display, root, OutcomeState.Placed, $"Neu abgelegt: {string.Join(", ", placed.Select(Path.GetFileName))}{removedText}", hints, placed, stored)
            : new DeliveryOutcome(product, display, root, OutcomeState.Current, "Aktuell" + removedText, hints, [], stored);
    }

    /// <summary>Entfernt eine eigene ältere Datei nur, wenn sie in der Ablage liegt und seit dem Ablegen bytegleich ist.</summary>
    private static async Task<bool> RemoveIfUnchangedAsync(DeliveryContext context, PlacedFile old, List<string> hints, CancellationToken cancellationToken)
    {
        if (!File.Exists(old.Path) || !SafePaths.IsInside(context.ReleaseRoot, old.Path)) return false;
        if (await AssetPlacer.Sha256Async(old.Path, cancellationToken).ConfigureAwait(false) != old.Sha256)
        {
            hints.Add($"{Path.GetFileName(old.Path)} (Version {old.Version}) wurde seit dem Ablegen verändert und bleibt liegen.");
            return false;
        }
        try
        {
            File.Delete(old.Path);
            context.Log.Info($"Ältere Fassung entfernt: {old.Path}");
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            hints.Add($"{Path.GetFileName(old.Path)} (Version {old.Version}) ließ sich nicht entfernen: {exception.Message}");
            return false;
        }
    }

    private static string? WindowsProduct(string? props)
    {
        if (props is null) return null;
        try
        {
            var values = XDocument.Parse(props).Root?.Elements("PropertyGroup").Elements("Product").Select(element => element.Value.Trim()).Distinct().ToList();
            return values is { Count: 1 } && values[0].Length > 0 && !values[0].Contains("$(", StringComparison.Ordinal) ? values[0] : null;
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }
}

/// <summary>Daten aus signing/release.json (Baustein android-release): Produktname und Unterordner je APK.</summary>
public sealed record AndroidRelease(string? Product, IReadOnlyList<(string Art, string Pattern)> Apks)
{
    public static async Task<AndroidRelease?> ReadAsync(DeliveryContext context, ReleaseCandidate candidate, CancellationToken cancellationToken)
    {
        var text = await context.ReadStandardFileAsync(candidate, "signing/release.json", cancellationToken).ConfigureAwait(false);
        if (text is null) return null;
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            var product = root.TryGetProperty("produkt", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null;
            var apks = new List<(string, string)>();
            if (root.TryGetProperty("apks", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var apk in list.EnumerateArray())
                {
                    if (apk.TryGetProperty("art", out var art) && apk.TryGetProperty("datei", out var file)
                        && art.GetString() is { Length: > 0 } artName && file.GetString() is { Length: > 0 } pattern)
                    {
                        apks.Add((artName, pattern));
                    }
                }
            }
            return new AndroidRelease(product, apks);
        }
        catch (JsonException)
        {
            context.Log.Warn($"signing/release.json von {candidate.Key} ist unlesbar.");
            return null;
        }
    }

    /// <summary>Unterordner zu einer Release-Datei; GitHub ersetzt Leerzeichen in Dateinamen durch Punkte.</summary>
    public string? ArtFor(string assetName, string version)
    {
        foreach (var (art, pattern) in Apks)
        {
            var expected = pattern.Replace("{version}", version, StringComparison.Ordinal);
            if (string.Equals(expected, assetName, StringComparison.Ordinal) || string.Equals(expected.Replace(' ', '.'), assetName, StringComparison.Ordinal)) return art;
        }
        return null;
    }
}

public static class ProductNames
{
    /// <summary>
    /// Produktname nach Standard aus dem Release-Titel, sonst aus der Standarddatei am Tag, sonst Bereichs- beziehungsweise
    /// Repository-Name – die Rückfälle werden als Hinweis sichtbar.
    /// </summary>
    public static string Resolve(ReleaseCandidate candidate, string? fromStandardFile, List<string> hints)
    {
        var fromTitle = ProductNaming.FromTitle(candidate.Release.Name, candidate.Tag.Version);
        string? chosen;
        if (fromTitle is not null)
        {
            chosen = fromTitle;
        }
        else if (!string.IsNullOrWhiteSpace(fromStandardFile))
        {
            chosen = fromStandardFile;
            hints.Add($"Release-Titel „{candidate.Release.Name}“ hat nicht die Form „<Produktname> <Version>“; Produktname aus der Projektdatei am Tag.");
        }
        else
        {
            chosen = candidate.IsMonorepoArea ? candidate.Tag.Area : candidate.RepositoryName;
            hints.Add($"Produktname nicht ermittelbar (Release-Titel „{candidate.Release.Name}“); verwendet wird „{chosen}“.");
        }
        var folder = ProductNaming.ToFolderName(chosen) ?? ProductNaming.ToFolderName(candidate.RepositoryName) ?? "Unbenannt";
        if (folder != chosen) hints.Add($"Produktname „{chosen}“ enthält unzulässige Zeichen; Ordner „{folder}“.");
        return folder;
    }
}
