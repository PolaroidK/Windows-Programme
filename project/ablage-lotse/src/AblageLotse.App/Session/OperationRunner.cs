using AblageLotse.Core;

namespace AblageLotse.App;

/// <summary>Rückmeldungen und Rückfragen, die Aktionen von der Oberfläche benötigen.</summary>
internal interface IUserPrompts
{
    void SetStatus(string message);
    void ShowError(string message, string title = "AblageLotse");
    bool Confirm(string message, string title);
    string? AskName(string title, string description, string initial);
    void ShowReport(IReadOnlyList<ImportResult> report);
    /// <summary>Passwort der Zugänge; <c>null</c> bei Abbruch.</summary>
    char[]? AskPassphrase(bool newArchive);
    CredentialChoice ChooseCredentials(CredentialConflict conflict);
}

/// <summary>Führt höchstens einen abbrechbaren Vorgang gleichzeitig aus.</summary>
internal sealed class OperationRunner(IUserPrompts prompts)
{
    private CancellationTokenSource? current;
    public bool IsRunning => current != null;
    public event Action<bool>? BusyChanged;
    /// <summary>Wird nach jedem Vorgang aufgerufen, auch nach Fehlern.</summary>
    public Func<Task>? Completed { get; set; }
    public void Cancel() => current?.Cancel();

    public async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (current != null) return;
        current = new CancellationTokenSource();
        BusyChanged?.Invoke(true);
        try { await action(current.Token); }
        catch (OperationCanceledException) { prompts.SetStatus("Vorgang abgebrochen. Bereits übernommene Dateien und Originale bleiben erhalten."); }
        catch (Exception ex)
        {
            prompts.SetStatus(ex.Message);
            prompts.ShowError(ex.Message);
        }
        finally
        {
            current.Dispose(); current = null;
            BusyChanged?.Invoke(false);
            if (Completed != null) await Completed();
        }
    }
}
