using Brieftaube.Core.Catalog;
using Brieftaube.Core.Delivery;
using Brieftaube.Core.GitHub;
using Brieftaube.Core.Storage;

namespace Brieftaube.Core.Sync;

/// <summary>Ergebnis eines Abgleichs für Anzeige und Benachrichtigungen.</summary>
public sealed record SyncReport(
    DateTimeOffset At,
    IReadOnlyList<ProductStatus> Products,
    IReadOnlyList<string> NewFiles,
    IReadOnlyList<ProductStatus> NeedsAttention,
    string Message,
    SyncAbort Abort = SyncAbort.None,
    DateTimeOffset? RetryAt = null,
    string? SelfUpdate = null)
{
    public bool Completed => Abort == SyncAbort.None;
}

public enum SyncAbort
{
    None,
    /// <summary>Anmeldung fehlt, ist abgelaufen oder wurde entzogen.</summary>
    SignInRequired,
    /// <summary>Rate-Limit; nächster Versuch frühestens zu <see cref="SyncReport.RetryAt"/>.</summary>
    RateLimited,
    /// <summary>GitHub oder das Netz ist nicht erreichbar.</summary>
    Offline,
}

/// <summary>
/// Abgleich aller Repositories des angemeldeten Kontos mit der Ablage. Fehler eines Produkts bleiben auf dieses
/// beschränkt; Anmeldung, Rate-Limit und Netzausfall beenden den Lauf, bisher bekannte Stände bleiben stehen.
/// </summary>
public sealed class SyncEngine(GitHubApi api, AppPaths paths, StateStore stateStore, IResponseCache cache, ILog log, string? ownProductName = null, Func<DateTimeOffset>? clock = null)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private PlacementLedger _ledger = new();
    private readonly Func<DateTimeOffset> _clock = clock ?? (() => DateTimeOffset.Now);

    public async Task<SyncReport> RunAsync(Settings settings, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await RunLockedAsync(settings, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<SyncReport> RunLockedAsync(Settings settings, CancellationToken cancellationToken)
    {
        _newFiles.Clear();
        var started = _clock();
        var state = stateStore.Load();
        _ledger = PlacementLedger.Load(paths.LedgerFile, log);
        var previous = state.Products.ToDictionary(product => product.Key, StringComparer.Ordinal);
        var products = new Dictionary<string, ProductStatus>(StringComparer.Ordinal);
        var releaseRoot = paths.ResolveReleaseRoot(settings);
        log.Info($"Abgleich gestartet; Ablage {releaseRoot}.");
        try
        {
            var user = await api.GetUserAsync(cancellationToken).ConfigureAwait(false);
            state.Account = user.Login;
            var repositories = await api.ListOwnRepositoriesAsync(cancellationToken).ConfigureAwait(false);
            var known = state.Repositories.ToDictionary(repository => repository.FullName, StringComparer.OrdinalIgnoreCase);
            var summaries = new List<RepositorySummary>();
            foreach (var repository in repositories)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!settings.IsIncluded(repository.FullName))
                {
                    summaries.Add(new RepositorySummary(repository.FullName, repository.IsPrivate, known.TryGetValue(repository.FullName, out var old) && old.HasReleases));
                    continue;
                }
                IReadOnlyList<GitHubRelease> releases;
                try
                {
                    releases = (await api.ListReleasesAsync(repository.FullName, cancellationToken).ConfigureAwait(false)).Releases;
                }
                catch (GitHubAccessException exception)
                {
                    var key = repository.FullName + "#";
                    log.Warn($"Releases von {repository.FullName} nicht lesbar: {exception.Message}");
                    products[key] = new ProductStatus(key, repository.FullName, string.Empty, repository.Name, "–", null, null, previous.GetValueOrDefault(key)?.StoredVersion,
                        $"Releases nicht lesbar: {exception.Message}", StatusLevel.Error, [], null, false, null, _clock());
                    summaries.Add(new RepositorySummary(repository.FullName, repository.IsPrivate, known.TryGetValue(repository.FullName, out var old) && old.HasReleases));
                    continue;
                }
                summaries.Add(new RepositorySummary(repository.FullName, repository.IsPrivate, releases.Count > 0));
                foreach (var candidate in ReleaseCatalog.SelectNewest(repository.FullName, releases))
                {
                    products[candidate.Key] = await DeliverAsync(settings, releaseRoot, candidate, previous.GetValueOrDefault(candidate.Key), cancellationToken).ConfigureAwait(false);
                }
            }
            state.Repositories = summaries;
        }
        catch (GitHubAuthException exception)
        {
            return Abort(state, previous, products, SyncAbort.SignInRequired, $"Anmeldung erforderlich: {exception.Message}", null);
        }
        catch (GitHubRateLimitException exception)
        {
            return Abort(state, previous, products, SyncAbort.RateLimited, $"GitHub-Abfragegrenze erreicht; nächster Versuch ab {exception.RetryAt.ToLocalTime():HH:mm}.", exception.RetryAt);
        }
        catch (GitHubUnavailableException exception)
        {
            return Abort(state, previous, products, SyncAbort.Offline, $"GitHub nicht erreichbar: {exception.Message}", null);
        }

        var list = Order(products.Values);
        var newFiles = list.Where(product => product.Level == StatusLevel.New).SelectMany(product => NewFilesOf(product)).ToList();
        var attention = list.Where(product => product.Level is StatusLevel.Attention or StatusLevel.Error).ToList();
        var message = Summarize(list);
        state.Products = list;
        state.LastRun = started;
        state.LastRunMessage = message;
        Persist(state);
        // Das Ablagebuch nur nach einem Abgleich schreiben, in dem es geladen wurde.
        _ledger.Save(paths.LedgerFile);
        log.Info($"Abgleich beendet: {message}");
        var self = ownProductName is null ? null : list.FirstOrDefault(product =>
            product.Level == StatusLevel.New && string.Equals(product.ProductName, ProductNaming.ToFolderName(ownProductName), StringComparison.OrdinalIgnoreCase));
        return new SyncReport(started, list, newFiles, attention, message,
            SelfUpdate: self is null ? null : $"Neue Version {self.LatestVersion} von {ownProductName} liegt in der Ablage; zum Aktualisieren das Installationspaket ausführen.");
    }

    private readonly Dictionary<string, IReadOnlyList<string>> _newFiles = new(StringComparer.Ordinal);

    private IReadOnlyList<string> NewFilesOf(ProductStatus product) => _newFiles.GetValueOrDefault(product.Key) ?? [];

    private async Task<ProductStatus> DeliverAsync(Settings settings, string releaseRoot, ReleaseCandidate candidate, ProductStatus? previous, CancellationToken cancellationToken)
    {
        var strategy = DeliveryKinds.Strategies.First(item => item.Matches(candidate));
        var context = new DeliveryContext(api, releaseRoot, paths.StagingDirectory, settings, log, previous?.StoredVersion, _ledger);
        DeliveryOutcome outcome;
        try
        {
            outcome = await strategy.DeliverAsync(context, candidate, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or UserAppPackageException
                                              or DigestMismatchException or GitHubAccessException or InvalidDataException)
        {
            log.Error($"{candidate.Key} ({candidate.Release.TagName}): {strategy.Name} fehlgeschlagen.", exception);
            var name = previous?.ProductName ?? ProductNames.Resolve(candidate, null, []);
            return new ProductStatus(candidate.Key, candidate.Repository, candidate.Tag.Area, name, previous?.Kind ?? "–", candidate.DisplayVersion,
                candidate.Release.TagName, previous?.StoredVersion, $"Fehler: {exception.Message}", StatusLevel.Error, candidate.Hints, previous?.Folder, false, null, _clock());
        }
        _newFiles[candidate.Key] = outcome.NewFiles;
        var level = outcome.State switch
        {
            OutcomeState.Current => StatusLevel.Ok,
            OutcomeState.Placed or OutcomeState.Approved => StatusLevel.New,
            OutcomeState.NoFiles => StatusLevel.Info,
            OutcomeState.ReadyForApproval or OutcomeState.Conflict or OutcomeState.Warning => StatusLevel.Attention,
            _ => StatusLevel.Error,
        };
        return new ProductStatus(candidate.Key, candidate.Repository, candidate.Tag.Area, outcome.ProductName, outcome.Kind, candidate.DisplayVersion,
            candidate.Release.TagName, outcome.StoredVersion, outcome.StatusText, level, outcome.Hints, outcome.Folder,
            outcome.State == OutcomeState.ReadyForApproval, outcome.PreparedDirectory, _clock());
    }

    /// <summary>
    /// Repositories des Kontos samt Angabe, ob sie Releases haben – für die Auswahl in der Einrichtung, ohne
    /// etwas abzulegen. Release-Listen werden bedingt abgefragt und zählen dann nicht gegen das Rate-Limit.
    /// </summary>
    public async Task<IReadOnlyList<RepositorySummary>> RefreshRepositoriesAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var state = stateStore.Load();
            state.Account = (await api.GetUserAsync(cancellationToken).ConfigureAwait(false)).Login;
            var summaries = new List<RepositorySummary>();
            foreach (var repository in await api.ListOwnRepositoriesAsync(cancellationToken).ConfigureAwait(false))
            {
                bool hasReleases;
                try
                {
                    hasReleases = (await api.ListReleasesAsync(repository.FullName, cancellationToken).ConfigureAwait(false)).Releases.Count > 0;
                }
                catch (GitHubAccessException exception)
                {
                    log.Warn($"Releases von {repository.FullName} nicht lesbar: {exception.Message}");
                    hasReleases = false;
                }
                summaries.Add(new RepositorySummary(repository.FullName, repository.IsPrivate, hasReleases));
            }
            state.Repositories = summaries;
            Persist(state);
            return summaries;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Schreibt die vorbereitete UserApp samt Freigabe; danach lädt MyChannel Deploy sie hoch.</summary>
    public async Task<ProductStatus> ApproveAsync(Settings settings, string key, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var state = stateStore.Load();
            var product = state.Products.FirstOrDefault(item => item.Key == key) ?? throw new InvalidOperationException("Produkt nicht gefunden.");
            if (!product.CanApprove || product.PreparedDirectory is null || !Directory.Exists(product.PreparedDirectory)
                || !SafePaths.IsInside(paths.StagingDirectory, product.PreparedDirectory))
            {
                throw new InvalidOperationException("Für dieses Produkt liegt kein vorbereiteter Stand vor; bitte erneut prüfen.");
            }
            var outputRoot = Path.Combine(paths.ResolveReleaseRoot(settings), DeliveryKinds.KnuddelsUserApps);
            var result = UserAppPackageStrategy.Approve(product.PreparedDirectory, outputRoot);
            log.Info($"{key}: Freigabe {result.Approval} geschrieben ({result.FileCount} Dateien).");
            var updated = product with
            {
                StoredVersion = product.LatestVersion,
                Status = $"Version {product.LatestVersion} freigegeben",
                Level = StatusLevel.New,
                CanApprove = false,
                CheckedAt = _clock(),
            };
            state.Products = Order(state.Products.Select(item => item.Key == key ? updated : item));
            Persist(state);
            return updated;
        }
        finally
        {
            _gate.Release();
        }
    }

    private SyncReport Abort(AppState state, Dictionary<string, ProductStatus> previous, Dictionary<string, ProductStatus> done, SyncAbort reason, string message, DateTimeOffset? retryAt)
    {
        log.Warn($"Abgleich abgebrochen: {message}");
        // Bereits geprüfte Produkte übernehmen, übrige mit ihrem letzten bekannten Stand behalten.
        foreach (var (key, product) in previous) done.TryAdd(key, product);
        var list = Order(done.Values);
        state.Products = list;
        state.LastRun = _clock();
        state.LastRunMessage = message;
        Persist(state);
        // Das Ablagebuch nur nach einem Abgleich schreiben, in dem es geladen wurde.
        _ledger.Save(paths.LedgerFile);
        return new SyncReport(_clock(), list, [.. list.SelectMany(NewFilesOf)], [], message, reason, retryAt);
    }

    private void Persist(AppState state)
    {
        stateStore.Save(state);
        if (cache is FileResponseCache file) file.Save();
    }

    private static List<ProductStatus> Order(IEnumerable<ProductStatus> products) =>
        [.. products.OrderBy(product => product.ProductName, StringComparer.CurrentCultureIgnoreCase).ThenBy(product => product.Key, StringComparer.Ordinal)];

    private static string Summarize(IReadOnlyList<ProductStatus> products)
    {
        int Count(StatusLevel level) => products.Count(product => product.Level == level);
        var parts = new List<string> { $"{products.Count} Produkte" };
        if (Count(StatusLevel.New) > 0) parts.Add($"{Count(StatusLevel.New)} neu");
        if (products.Count(product => product.CanApprove) > 0) parts.Add($"{products.Count(product => product.CanApprove)} zur Freigabe");
        if (Count(StatusLevel.Attention) - products.Count(product => product.CanApprove) > 0) parts.Add($"{Count(StatusLevel.Attention) - products.Count(product => product.CanApprove)} mit Hinweis");
        if (Count(StatusLevel.Error) > 0) parts.Add($"{Count(StatusLevel.Error)} mit Fehler");
        return string.Join(", ", parts);
    }
}
