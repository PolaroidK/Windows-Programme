using Brieftaube.Core.Catalog;
using Brieftaube.Core.GitHub;
using Brieftaube.Core.Storage;

namespace Brieftaube.Core.Delivery;

public enum OutcomeState
{
    /// <summary>Alle Dateien liegen geprüft in der Ablage.</summary>
    Current,
    /// <summary>In diesem Lauf neu abgelegt.</summary>
    Placed,
    /// <summary>Geprüft vorbereitet; wartet auf „Freigeben“.</summary>
    ReadyForApproval,
    /// <summary>UserApp-Stand und Freigabe in diesem Lauf geschrieben.</summary>
    Approved,
    /// <summary>Release ohne Dateien; lokal bereitstellen.</summary>
    NoFiles,
    /// <summary>Vorhandene abweichende Datei; nichts überschrieben.</summary>
    Conflict,
    /// <summary>Hinweis, der eine Entscheidung braucht (etwa fehlende Prüfsumme).</summary>
    Warning,
    Error,
}

public sealed record DeliveryOutcome(
    string ProductName,
    string Kind,
    string? Folder,
    OutcomeState State,
    string StatusText,
    IReadOnlyList<string> Hints,
    IReadOnlyList<string> NewFiles,
    string? StoredVersion,
    string? PreparedDirectory = null);

public interface IDeliveryStrategy
{
    string Name { get; }
    bool Matches(ReleaseCandidate candidate);
    Task<DeliveryOutcome> DeliverAsync(DeliveryContext context, ReleaseCandidate candidate, CancellationToken cancellationToken);
}

/// <summary>Alles, was ein Ablageverfahren für ein Release braucht.</summary>
public sealed class DeliveryContext(GitHubApi api, string releaseRoot, string stagingRoot, Settings settings, ILog log, string? previousStoredVersion,
    PlacementLedger? ledger = null)
{
    private readonly Dictionary<string, string?> _files = new(StringComparer.Ordinal);

    public GitHubApi Api { get; } = api;
    public string ReleaseRoot { get; } = releaseRoot;
    public string StagingRoot { get; } = stagingRoot;
    public Settings Settings { get; } = settings;
    public ILog Log { get; } = log;
    public string? PreviousStoredVersion { get; } = previousStoredVersion;
    /// <summary>Von Brieftaube selbst abgelegte Dateien je Produkt.</summary>
    public PlacementLedger Ledger { get; } = ledger ?? new PlacementLedger();
    public AssetPlacer Placer => new(Api, Log);

    /// <summary>
    /// Standarddatei der Produktwurzel am Tag: im Monorepo project/&lt;bereich&gt;/ oder dessen innere project/-Ebene,
    /// im Einzelrepo project/. Null, wenn sie dort nicht liegt.
    /// </summary>
    public async Task<string?> ReadStandardFileAsync(ReleaseCandidate candidate, string relativePath, CancellationToken cancellationToken)
    {
        string[] roots = candidate.IsMonorepoArea ? [$"project/{candidate.Tag.Area}/", $"project/{candidate.Tag.Area}/project/"] : ["project/"];
        foreach (var root in roots)
        {
            var key = $"{candidate.Repository}@{candidate.Release.TagName}:{root}{relativePath}";
            if (!_files.TryGetValue(key, out var content))
            {
                content = await Api.GetFileAtRefAsync(candidate.Repository, root + relativePath, candidate.Release.TagName, cancellationToken).ConfigureAwait(false);
                _files[key] = content;
            }
            if (content is not null) return content;
        }
        return null;
    }
}
