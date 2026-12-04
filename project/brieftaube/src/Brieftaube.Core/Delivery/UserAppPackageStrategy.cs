using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Brieftaube.Core.Catalog;
using Brieftaube.Core.GitHub;

namespace Brieftaube.Core.Delivery;

/// <summary>
/// UserApp-Release mit genau zwei Dateien: &lt;bereich&gt;-userapp.zip (Uploadordner an der ZIP-Wurzel) und
/// &lt;bereich&gt;-freigabe.json (Manifest). Beide werden gegen den GitHub-Digest geprüft, entpackt und exakt gegen
/// das Manifest abgeglichen. Bereitgestellt wird wie userapp-publish.cjs, standardmäßig erst nach „Freigeben“.
/// </summary>
public sealed class UserAppPackageStrategy : IDeliveryStrategy
{
    public const string PackageSuffix = "-userapp.zip";
    public const string ManifestSuffix = "-freigabe.json";
    private const string ManifestFile = "freigabe.json";
    private const string PackageFile = "paket.zip";
    private const string ContentFolder = "inhalt";
    private const string MarkerFile = "geprueft.json";

    public string Name => "UserApp-Paket mit Freigabe";

    public bool Matches(ReleaseCandidate candidate) => Pair(candidate) is not null;

    public async Task<DeliveryOutcome> DeliverAsync(DeliveryContext context, ReleaseCandidate candidate, CancellationToken cancellationToken)
    {
        var hints = new List<string>(candidate.Hints);
        var (package, manifestAsset) = Pair(candidate)!.Value;
        if (candidate.IsMonorepoArea && !package.Name.Equals(candidate.Tag.Area + PackageSuffix, StringComparison.Ordinal))
        {
            hints.Add($"Paketname „{package.Name}“ passt nicht zum Bereich „{candidate.Tag.Area}“.");
        }
        var fallbackName = ProductNames.Resolve(candidate, null, []);
        if (package.Sha256 is null || manifestAsset.Sha256 is null)
        {
            return new DeliveryOutcome(fallbackName, DeliveryKinds.KnuddelsUserApps, null, OutcomeState.Warning,
                "GitHub nennt keine Prüfsumme; UserApp-Paket nicht geladen", hints, [], context.PreviousStoredVersion);
        }

        var prepared = await PrepareAsync(context, candidate, package, manifestAsset, cancellationToken).ConfigureAwait(false);
        var manifest = prepared.Manifest;
        var outputRoot = Path.Combine(context.ReleaseRoot, DeliveryKinds.KnuddelsUserApps);
        var folder = Path.Combine(outputRoot, manifest.AppName);
        if (candidate.Tag.FollowsStandard && candidate.Tag.Version != manifest.AppVersion)
        {
            return new DeliveryOutcome(manifest.AppName, DeliveryKinds.KnuddelsUserApps, folder, OutcomeState.Error,
                $"Freigabe (Version {manifest.AppVersion}) passt nicht zum Release {candidate.Release.TagName}", hints, [], context.PreviousStoredVersion);
        }

        var existing = ReadDeployed(outputRoot, manifest.AppName);
        if (existing is not null)
        {
            var compare = TagScheme.Compare(existing.Value.VersionParts, manifest.VersionParts);
            if (UserAppPackage.SameFiles(existing.Value.Files, manifest.Files) && compare == 0)
            {
                return new DeliveryOutcome(manifest.AppName, DeliveryKinds.KnuddelsUserApps, folder, OutcomeState.Current, "Aktuell und freigegeben", hints, [], manifest.AppVersion);
            }
            if (compare > 0)
            {
                return new DeliveryOutcome(manifest.AppName, DeliveryKinds.KnuddelsUserApps, folder, OutcomeState.Warning,
                    $"Freigegebener Stand {existing.Value.Version} ist neuer als das Release; nichts geändert", hints, [], existing.Value.Version);
            }
            if (compare == 0 && existing.Value.Build == manifest.BuildNumber)
            {
                return new DeliveryOutcome(manifest.AppName, DeliveryKinds.KnuddelsUserApps, folder, OutcomeState.Conflict,
                    $"Freigegebener Stand {existing.Value.Version} weicht vom Release ab; nicht überschrieben", hints, [], existing.Value.Version);
            }
        }

        var stored = existing?.Version ?? context.PreviousStoredVersion;
        if (!context.Settings.IsAutoApprove(candidate.Key))
        {
            return new DeliveryOutcome(manifest.AppName, DeliveryKinds.KnuddelsUserApps, folder, OutcomeState.ReadyForApproval,
                $"Neue Version {manifest.AppVersion} bereit – Freigeben", hints, [], stored, prepared.Directory);
        }
        var result = Approve(prepared.Directory, outputRoot);
        context.Log.Info($"UserApp {UserAppPackage.Describe(manifest)} automatisch freigegeben ({result.FileCount} Dateien).");
        return new DeliveryOutcome(manifest.AppName, DeliveryKinds.KnuddelsUserApps, folder, OutcomeState.Approved,
            $"Version {manifest.AppVersion} freigegeben", hints, [result.Approval], manifest.AppVersion);
    }

    /// <summary>Schreibt Uploadordner und Freigabe aus einem vorbereiteten Stand.</summary>
    public static PublishResult Approve(string preparedDirectory, string outputRoot)
    {
        var bytes = File.ReadAllBytes(Path.Combine(preparedDirectory, ManifestFile));
        var manifest = UserAppPackage.ParseManifest(bytes);
        return UserAppPublisher.Publish(Path.Combine(preparedDirectory, ContentFolder), outputRoot, manifest, bytes);
    }

    private static (GitHubAsset Package, GitHubAsset Manifest)? Pair(ReleaseCandidate candidate)
    {
        var assets = candidate.Release.Assets;
        if (assets.Count != 2) return null;
        var package = assets.FirstOrDefault(asset => asset.Name.EndsWith(PackageSuffix, StringComparison.Ordinal));
        var manifest = assets.FirstOrDefault(asset => asset.Name.EndsWith(ManifestSuffix, StringComparison.Ordinal));
        if (package is null || manifest is null) return null;
        return package.Name[..^PackageSuffix.Length] == manifest.Name[..^ManifestSuffix.Length] ? (package, manifest) : null;
    }

    private sealed record Prepared(string Directory, UserAppManifest Manifest);

    private sealed record Marker(string Package, string Manifest);

    /// <summary>Geprüfter Stand je Produkt und Tag im Programmdatenordner; wird wiederverwendet, solange die Digests gleich sind.</summary>
    private static async Task<Prepared> PrepareAsync(DeliveryContext context, ReleaseCandidate candidate, GitHubAsset package, GitHubAsset manifestAsset, CancellationToken cancellationToken)
    {
        var productFolder = Path.Combine(context.StagingRoot, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(candidate.Key)))[..16]);
        var directory = Path.Combine(productFolder, ProductNaming.ToFolderName(candidate.Release.TagName.Replace('/', '_')) ?? "release");
        var markerPath = Path.Combine(directory, MarkerFile);
        var expected = new Marker(package.Sha256!, manifestAsset.Sha256!);
        if (File.Exists(markerPath))
        {
            try
            {
                if (JsonSerializer.Deserialize<Marker>(File.ReadAllBytes(markerPath)) == expected)
                {
                    var bytes = File.ReadAllBytes(Path.Combine(directory, ManifestFile));
                    var manifest = UserAppPackage.ParseManifest(bytes);
                    if (Convert.ToHexStringLower(SHA256.HashData(bytes)) == expected.Manifest
                        && UserAppPackage.SameFiles(manifest.Files, UserAppPackage.Inventory(Path.Combine(directory, ContentFolder))))
                    {
                        return new Prepared(directory, manifest);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or JsonException or UserAppPackageException)
            {
                context.Log.Warn($"Vorbereiteter Stand {directory} ist unbrauchbar und wird neu geladen: {exception.Message}");
            }
        }

        // Ältere vorbereitete Stände desselben Produkts werden ersetzt; nie die Ablage selbst.
        if (Directory.Exists(productFolder)) Directory.Delete(productFolder, recursive: true);
        var work = directory + ".laden-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(work);
        try
        {
            var placer = context.Placer;
            if (await placer.PlaceAsync(manifestAsset, Path.Combine(work, ManifestFile), cancellationToken).ConfigureAwait(false) != PlaceResult.Placed
                || await placer.PlaceAsync(package, Path.Combine(work, PackageFile), cancellationToken).ConfigureAwait(false) != PlaceResult.Placed)
            {
                throw new UserAppPackageException("Das UserApp-Paket konnte nicht geprüft geladen werden.");
            }
            var bytes = File.ReadAllBytes(Path.Combine(work, ManifestFile));
            var manifest = UserAppPackage.ParseManifest(bytes);
            UserAppPackage.ExtractVerified(Path.Combine(work, PackageFile), Path.Combine(work, ContentFolder), manifest);
            File.Delete(Path.Combine(work, PackageFile));
            File.WriteAllBytes(Path.Combine(work, MarkerFile), JsonSerializer.SerializeToUtf8Bytes(expected));
            Directory.Move(work, directory);
            return new Prepared(directory, manifest);
        }
        finally
        {
            if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
        }
    }

    private readonly record struct Deployed(string Version, int[]? VersionParts, long Build, IReadOnlyList<ManifestFile> Files);

    /// <summary>Bereits freigegebener Stand laut .freigaben/&lt;appName&gt;.json; null ohne Freigabe.</summary>
    private static Deployed? ReadDeployed(string outputRoot, string appName)
    {
        var approval = Path.Combine(outputRoot, UserAppPublisher.ApprovalsFolder, appName + ".json");
        if (!File.Exists(approval)) return null;
        var bytes = File.ReadAllBytes(approval);
        var files = UserAppPublisher.ReadExisting(bytes, appName);
        using var document = JsonDocument.Parse(bytes.AsMemory(bytes.AsSpan().StartsWith("﻿"u8) ? 3 : 0));
        var version = document.RootElement.TryGetProperty("appVersion", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
        var build = document.RootElement.TryGetProperty("buildNumber", out var number) && number.TryGetInt64(out var parsed) ? parsed : 0;
        return new Deployed(version, TagScheme.Parse("v" + version).VersionParts, build, files);
    }
}
