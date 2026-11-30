using AblageLotse.Core;

namespace AblageLotse.App;

/// <summary>Hauptablagen löschen und wiederherstellen, einschließlich ihrer gemerkten Zuordnungen.</summary>
internal sealed class AreaActions(ActionContext context)
{
    private ArchiveSession Session => context.Session;
    private ArchiveRepository Repository => context.Repository;
    private IUserPrompts Prompts => context.Prompts;
    public event Action<string>? Deleted;

    public async Task<ArchiveRepository.AreaDeletion?> InspectAsync(string area)
    {
        ArchiveRepository.AreaDeletion? plan = null;
        await context.Operations.RunAsync(async token => plan = await Task.Run(() => Repository.InspectAreaDeletion(area, token), token));
        return plan;
    }

    public async Task<WindowsRecycleBin.Receipt?> DeleteAsync(ArchiveRepository.AreaDeletion plan)
    {
        WindowsRecycleBin.Receipt? receipt = null;
        await context.Operations.RunAsync(async token =>
        {
            var previous = Session.Rules.Rules.ToArray();
            // Erst die Zuordnungen sichern. Schlägt das fehl, bleibt die Ablage unberührt.
            try
            {
                var batch = Session.Rules.PauseForDeletion(plan.Area);
                Session.SaveRules();
                Prompts.SetStatus("Ablage wird in den Windows-Papierkorb verschoben …");
                receipt = await Task.Run(() => Repository.RecycleAreaAsync(plan, token), token);
                if (Session.Rules.ConfirmDeletion(batch, receipt.RecycledPath)) Session.SaveRules();
            }
            catch (Exception failure) { throw RestoreAfterFailure(plan, previous, failure); }
            Deleted?.Invoke(plan.Area);
            Prompts.SetStatus($"„{plan.Area}“ liegt im Papierkorb. Über „Gelöschte Ablagen …“ direkt wiederherstellen. GitHub-Sicherung ist noch ausstehend.");
        });
        return receipt;
    }

    private IOException RestoreAfterFailure(ArchiveRepository.AreaDeletion plan, SortRule[] previous, Exception failure)
    {
        bool unchanged = false;
        try { unchanged = Repository.InspectAreaDeletion(plan.Area) == plan; } catch (IOException) { }
        if (unchanged)
        {
            Session.RestoreRules(previous);
            try { Session.SaveRules(); }
            catch (Exception restoreFailure) { return new("Die Papierkorb-Aktion ist fehlgeschlagen. Die Zuordnungen konnten nicht zurückgespeichert werden. Bitte Ablage, Papierkorb und Zuordnungen prüfen.", new AggregateException(failure, restoreFailure)); }
        }
        return new("Die Papierkorb-Aktion wurde nicht abgeschlossen. Bitte Ablage und Papierkorb prüfen. " +
            (unchanged ? "" : "Betroffene gemerkte Zuordnungen bleiben vorsorglich deaktiviert. ") + failure.Message, failure);
    }

    public async Task<IReadOnlyList<WindowsRecycleBin.DeletedArea>?> FindDeletedAsync()
    {
        IReadOnlyList<WindowsRecycleBin.DeletedArea>? entries = null;
        await context.Operations.RunAsync(async token =>
        {
            Prompts.SetStatus("Gelöschte Ablagen werden im Windows-Papierkorb gesucht …");
            entries = await WindowsRecycleBin.ListAreasAsync(Repository.Root, token);
            Prompts.SetStatus($"{entries.Count} gelöschte Ablagen gefunden.");
        });
        return entries;
    }

    public async Task<string?> RestoreAsync(WindowsRecycleBin.DeletedArea entry, string name, bool includeUntracked = false)
    {
        string? restored = null;
        await context.Operations.RunAsync(async token =>
        {
            Prompts.SetStatus("Ablage wird wiederhergestellt …");
            restored = await Task.Run(() => Repository.RestoreAreaAsync(entry, name, token), token);
            if (restored != entry.Name) context.FollowFavorites([new(entry.Name, restored)]);
            var previous = Session.Rules.Rules.ToArray();
            (int Activated, int Missing) result;
            try
            {
                result = Session.Rules.RestoreDeletedArea(entry.Name, entry.Receipt.RecycledPath, restored, target => Directory.Exists(Repository.Resolve(target)), includeUntracked);
                Session.SaveRules();
            }
            catch (Exception failure)
            {
                Session.RestoreRules(previous);
                throw new IOException("Die Ablage wurde wiederhergestellt, aber die Zuordnungen konnten nicht gespeichert werden. Bitte unter „Gemerkte Zuordnungen“ prüfen und bei Bedarf aktivieren. " + failure.Message, failure);
            }
            Prompts.SetStatus($"„{restored}“ wurde wiederhergestellt. " +
                (result.Activated == 1 ? "1 gemerkte Zuordnung wieder aktiviert." : $"{result.Activated} gemerkte Zuordnungen wieder aktiviert.") +
                (result.Missing == 1 ? " 1 Zuordnung bleibt wegen eines fehlenden Zielordners deaktiviert." : result.Missing > 1 ? $" {result.Missing} Zuordnungen bleiben wegen fehlender Zielordner deaktiviert." : ""));
        });
        return restored;
    }
}
