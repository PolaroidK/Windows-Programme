namespace Brieftaube.Core.GitHub;

/// <summary>Fehler, die einen ganzen Abgleich beenden; die Meldungen sind für die Oberfläche bestimmt.</summary>
public abstract class GitHubException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Anmeldung fehlt, ist abgelaufen oder wurde entzogen.</summary>
public sealed class GitHubAuthException(string message) : GitHubException(message);

/// <summary>Rate-Limit erreicht; erst ab <see cref="RetryAt"/> wieder abfragen.</summary>
public sealed class GitHubRateLimitException(DateTimeOffset retryAt)
    : GitHubException($"GitHub-Abfragelimit erreicht; nächster Versuch ab {retryAt.ToLocalTime():HH:mm} Uhr.")
{
    public DateTimeOffset RetryAt { get; } = retryAt;
}

/// <summary>Keine Verbindung, Zeitüberschreitung oder Störung bei GitHub.</summary>
public sealed class GitHubUnavailableException(string message, Exception? inner = null) : GitHubException(message, inner);

/// <summary>Zugriff verweigert oder Ressource nicht vorhanden; betrifft nur das jeweilige Repository.</summary>
public sealed class GitHubAccessException(string message, int statusCode) : GitHubException(message)
{
    public int StatusCode { get; } = statusCode;
}
