using Brieftaube.Core.Storage;

namespace Brieftaube.Core.Auth;

/// <summary>Liefert der GitHub-Schnittstelle das aktuelle Zugriffstoken.</summary>
public interface ITokenSource
{
    Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken);

    /// <summary>Nach HTTP 401: true, wenn ein erneuertes Token bereitsteht.</summary>
    Task<bool> RenewAfterRejectionAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Anmeldung je Windows-Benutzer: Token aus der Anmeldeinformationsverwaltung, Erneuerung kurz vor Ablauf,
/// Abmelden. Eine abgelaufene oder entzogene Anmeldung wird gemeldet, nicht still wiederholt.
/// </summary>
public sealed class AuthService(ITokenStore store, ILog log, DeviceFlowClient? deviceFlow = null, Func<DateTimeOffset>? clock = null) : ITokenSource
{
    private static readonly TimeSpan RenewalMargin = TimeSpan.FromMinutes(5);
    private readonly Func<DateTimeOffset> _clock = clock ?? (() => DateTimeOffset.UtcNow);
    private readonly SemaphoreSlim _gate = new(1, 1);

    public bool CanUseDeviceFlow => deviceFlow is not null;
    public DeviceFlowClient? DeviceFlow => deviceFlow;
    public bool IsSignedIn => store.Read() is not null;

    public event EventHandler? SignedOut;

    public void SavePersonalToken(string token)
    {
        var trimmed = token.Trim();
        if (trimmed.Length < 20 || trimmed.Any(char.IsWhiteSpace)) throw new ArgumentException("Das Token ist unvollständig.", nameof(token));
        store.Save(new StoredCredential(StoredCredential.PersonalToken, trimmed));
        log.Info("Anmeldung mit persönlichem Token gespeichert.");
    }

    public void SaveDeviceCredential(StoredCredential credential)
    {
        store.Save(credential);
        log.Info("Anmeldung per Gerätecode gespeichert.");
    }

    public void SignOut()
    {
        store.Delete();
        log.Info("Abgemeldet.");
        SignedOut?.Invoke(this, EventArgs.Empty);
    }

    public async Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        var credential = store.Read();
        if (credential?.ExpiresAt is { } expires && expires - RenewalMargin <= _clock())
        {
            // Scheitert die Erneuerung, beantwortet GitHub das alte Token mit 401 und die Oberfläche fordert zur Anmeldung auf.
            credential = await RenewAsync(credential, cancellationToken).ConfigureAwait(false) ?? credential;
        }
        return credential?.AccessToken;
    }

    public async Task<bool> RenewAfterRejectionAsync(CancellationToken cancellationToken)
    {
        var credential = store.Read();
        return credential is not null && await RenewAsync(credential, cancellationToken).ConfigureAwait(false) is not null;
    }

    private async Task<StoredCredential?> RenewAsync(StoredCredential credential, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var current = store.Read();
            if (current is not null && current.AccessToken != credential.AccessToken) return current;
            var renewed = deviceFlow is null ? null : await deviceFlow.RefreshAsync(credential, cancellationToken).ConfigureAwait(false);
            if (renewed is null)
            {
                log.Warn("Die GitHub-Anmeldung ist abgelaufen oder wurde entzogen.");
                return null;
            }
            store.Save(renewed);
            log.Info("GitHub-Anmeldung erneuert.");
            return renewed;
        }
        catch (DeviceFlowException exception)
        {
            log.Warn($"Erneuerung der Anmeldung fehlgeschlagen: {exception.Message}");
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }
}
