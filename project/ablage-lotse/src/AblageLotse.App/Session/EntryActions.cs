using AblageLotse.Core;

namespace AblageLotse.App;

/// <summary>Gemeinsame Abhängigkeiten der Aktionen eines verbundenen Archivs.</summary>
internal sealed record ActionContext(ArchiveSession Session, OperationRunner Operations, IUserPrompts Prompts)
{
    public ArchiveRepository Repository => Session.Repository;

    public void FollowFavorites(IEnumerable<ArchiveMove> moves)
    {
        try { Session.Favorites.Follow(moves.ToArray()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Prompts.SetStatus("Favoriten konnten nicht nachgeführt werden: " + ex.Message); }
    }

    /// <summary>Führt Favoriten nach und legt genau einen Rücknahmeschritt an.</summary>
    public void RecordMoves(string label, IReadOnlyList<ArchiveMove> moves)
    {
        if (moves.Count == 0) return;
        FollowFavorites(moves);
        Session.Undo.Push(label, () => Operations.RunAsync(async token =>
        {
            foreach (var group in moves.GroupBy(m => ArchiveBrowser.Parent(m.Source)))
                await Task.Run(() => Repository.MoveEntriesAsync(group.Select(m => m.Destination), group.Key, token), token);
            FollowFavorites(moves.Select(m => new ArchiveMove(m.Destination, m.Source)));
            Prompts.SetStatus(label + " rückgängig gemacht.");
        }));
    }
}

/// <summary>Ordnen, Umbenennen, Löschen, Kopieren und Wiederherstellen einzelner Einträge.</summary>
internal sealed class EntryActions(ActionContext context)
{
    private ArchiveSession Session => context.Session;
    private ArchiveRepository Repository => context.Repository;
    private OperationRunner Operations => context.Operations;
    private IUserPrompts Prompts => context.Prompts;
    /// <summary>Wird noch innerhalb des Vorgangs gemeldet, damit Ansicht und Verlauf vor dem Abgleich stimmen.</summary>
    public event Action<ArchiveMove>? Renamed;

    public async Task<string?> CreateFolderAsync(string parent, string name, bool withSubfolders = false)
    {
        string? created = null;
        await Operations.RunAsync(async token =>
        {
            Prompts.SetStatus("Ordner wird angelegt …");
            var folder = created = await Task.Run(() => Repository.CreateFolderAsync(parent, name, token), token);
            if (withSubfolders)
                foreach (var subfolder in ArchiveAreas.ProjectSubfolders) await Task.Run(() => Repository.CreateFolderAsync(folder, subfolder, token), token);
            Prompts.SetStatus(withSubfolders ? "Ordner mit „Bilder“ und „Prompts“ angelegt." : "Ordner angelegt.");
        });
        return created;
    }

    public async Task<int> MoveAsync(string[] paths, string folder)
    {
        int count = 0;
        await Operations.RunAsync(async token =>
        {
            Prompts.SetStatus("Auswahl wird verschoben …");
            var plan = ArchiveMoves.Plan(paths, folder);
            count = (await Task.Run(() => Repository.MoveEntriesAsync(paths, folder, token), token)).Count;
            context.RecordMoves("Verschieben", plan);
            Prompts.SetStatus(count == 0 ? "Auswahl liegt bereits im Zielordner." : count == 1 ? "Eintrag verschoben." : $"{count} Einträge verschoben.");
        });
        return count;
    }

    public Task AssignAsync(IReadOnlyList<ArchiveFile> selection, string area, string folder, string? keyword) => Operations.RunAsync(async token =>
    {
        await MoveFilesAsync("Zuordnen", selection.Select(f => (f, area, folder)), token);
        if (keyword != null) { Session.Rules.Remember(keyword, area + (folder.Length > 0 ? "/" + folder : "")); Session.SaveRules(); }
        Prompts.SetStatus(selection.Count == 1 ? "Datei verschoben." : $"{selection.Count} Dateien verschoben.");
    });

    public Task ApplyProposalsAsync(IReadOnlyList<MoveProposal> proposals) => Operations.RunAsync(async token =>
    {
        await MoveFilesAsync("Verschiebevorschläge", proposals.Select(p => (p.File, p.Decision.Area, p.Decision.Folder)), token);
        Prompts.SetStatus("Ausgewählte Verschiebevorschläge übernommen.");
    });

    private async Task MoveFilesAsync(string label, IEnumerable<(ArchiveFile File, string Area, string Folder)> requested, CancellationToken token)
    {
        var moves = new List<ArchiveMove>();
        try
        {
            foreach (var (file, area, folder) in requested)
            {
                var target = await Task.Run(() => Repository.MoveAsync(file, area, folder, token), token);
                if (target != file.RelativePath) moves.Add(new(file.RelativePath, target));
            }
        }
        // Auch ein abgebrochener Auftrag bleibt für die bereits verschobenen Dateien rücknehmbar.
        finally { context.RecordMoves(label, moves); }
    }

    public async Task<string?> RenameAsync(string source, string name, bool record = true)
    {
        string? destination = null;
        await Operations.RunAsync(async token =>
        {
            var oldRules = Session.Rules.Rules.ToArray();
            destination = await Task.Run(() => Repository.RenameEntryAsync(source, name, token), token);
            string Map(string path) => path.Equals(source, StringComparison.OrdinalIgnoreCase) || path.StartsWith(source + "/", StringComparison.OrdinalIgnoreCase)
                ? destination + path[source.Length..] : path;
            try
            {
                for (int i = 0; i < Session.Rules.Rules.Count; i++)
                {
                    var rule = Session.Rules.Rules[i]; var parts = Map(rule.Area + (rule.Folder.Length > 0 ? "/" + rule.Folder : "")).Split('/');
                    Session.Rules.Rules[i] = rule with { Area = parts[0], Folder = string.Join('/', parts.Skip(1)) };
                }
                Session.SaveRules();
            }
            catch
            {
                Session.RestoreRules(oldRules);
                try { await Repository.RenameEntryAsync(destination, Path.GetFileName(source), CancellationToken.None); }
                catch { throw new IOException("Umbenannt, aber die Zuordnungen konnten nicht gespeichert und der Name nicht zurückgesetzt werden. Bitte die Zuordnungen prüfen."); }
                destination = null; throw;
            }
            var move = new ArchiveMove(source, destination);
            context.FollowFavorites([move]); Renamed?.Invoke(move);
            Prompts.SetStatus("Umbenannt.");
        });
        if (record && destination is { } renamed && renamed != source)
            Session.Undo.Push("Umbenennen", () => RenameAsync(renamed, source[(source.LastIndexOf('/') + 1)..], false));
        return destination;
    }

    public Task RecycleAsync(string[] paths) => Operations.RunAsync(async token =>
    {
        Prompts.SetStatus("Auswahl wird in den Papierkorb verschoben …");
        var result = await Task.Run(() => Repository.RecycleEntriesAsync(paths, token), token);
        if (result.Receipts.Count > 0)
            Session.Undo.Push("Löschen", () => Operations.RunAsync(async t =>
            {
                await Task.Run(() => Repository.RestoreEntriesAsync(result.Receipts, t), t);
                Prompts.SetStatus("Löschen rückgängig gemacht.");
            }));
        if (result.Failure != null) throw result.Failure;
        Prompts.SetStatus((result.Receipts.Count == 1 ? "1 Eintrag liegt" : $"{result.Receipts.Count} Einträge liegen") + " im Papierkorb. Strg + Z macht es rückgängig.");
    });

    public async Task<bool> CopyTemplateAsync(ArchiveFile template, string destination)
    {
        bool created = false;
        await Operations.RunAsync(async token =>
        {
            Prompts.SetStatus("Kopie wird erstellt …");
            await Task.Run(() => Repository.CopyTemplateAsync(template, destination, token), token);
            created = true; Prompts.SetStatus("Kopie erstellt.");
        });
        return created;
    }

    public async Task<IReadOnlyList<FileVersion>?> FindVersionsAsync(ArchiveFile file)
    {
        IReadOnlyList<FileVersion>? versions = null;
        await Operations.RunAsync(async token =>
        {
            Prompts.SetStatus("Frühere Fassungen werden gesucht …");
            versions = await Session.Git.HistoryAsync(file.RelativePath, token);
            Prompts.SetStatus("Bereit.");
        });
        return versions;
    }

    public Task RestoreVersionAsync(string path, FileVersion version, byte[] content) => Operations.RunAsync(async token =>
    {
        Prompts.SetStatus("Fassung wird wiederhergestellt …");
        // Noch nirgends gesicherte Änderungen bleiben zusätzlich als eigene Datei erhalten.
        bool unsaved = await Session.Git.HasUnsavedVersionAsync(path, token);
        var replaced = await Task.Run(() => Repository.ReplaceFileAsync(path, content, unsaved, cancellation: token), token);
        Session.Undo.Push("Wiederherstellen", () => Operations.RunAsync(async t =>
        {
            await Task.Run(() => Repository.ReplaceFileAsync(path, replaced.Previous, false, content, t), t);
            Prompts.SetStatus("Wiederherstellen rückgängig gemacht.");
        }));
        Prompts.SetStatus($"Fassung vom {version.Label} wiederhergestellt." + (replaced.Copy == null ? " Strg + Z macht es rückgängig." : $" Der ungesicherte Stand liegt als „{Path.GetFileName(replaced.Copy)}“ daneben."));
    });

    public Task SaveVersionCopyAsync(string destination, byte[] content) => Operations.RunAsync(async token =>
    {
        await Task.Run(() => Repository.WriteCopyAsync(destination, content, token), token);
        Prompts.SetStatus("Fassung als Kopie gespeichert.");
    });

    public void ToggleFavorites(string[] paths)
    {
        bool add = !paths.All(Session.Favorites.Contains);
        try
        {
            Session.Favorites.Set(paths, add);
            Prompts.SetStatus(add ? "Zu den Favoriten hinzugefügt." : "Aus den Favoriten entfernt.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Prompts.SetStatus("Favoriten konnten nicht gespeichert werden: " + ex.Message); }
    }

    public async Task UndoAsync()
    {
        if (Operations.IsRunning) return;
        if (Session.Undo.Pop() is { } step) await step.Revert();
        else Prompts.SetStatus("Nichts rückgängig zu machen.");
    }

    public Task SyncAsync() => Operations.RunAsync(async token => Prompts.SetStatus(await Session.Git.SyncAsync(conflicts =>
    {
        var names = string.Join("\n", conflicts.Take(8).Select(path => "• " + ArchiveBrowser.FriendlyPath(path))) + (conflicts.Count > 8 ? $"\n• und {conflicts.Count - 8} weitere" : "");
        return Task.FromResult(Prompts.Confirm("Hier und auf GitHub verschieden geändert:\n\n" + names +
            "\n\nBeide Fassungen behalten? Der GitHub-Stand behält den Namen, deine Fassung liegt als Kopie daneben.", "Abgleichen"));
    }, Prompts.SetStatus, token, administrative =>
    {
        var names = string.Join("\n", administrative.Select(path => "• " + path));
        return Task.FromResult(Prompts.Confirm("Im Archiv sind Verwaltungsänderungen vorgemerkt:\n\n" + names +
            "\n\nMitsichern? Gesichert wird genau der vorgemerkte Stand, mit derselben Prüfung wie bei jedem Abgleich. Ohne Mitsichern bleibt alles unverändert.", "Abgleichen"));
    }, Session.Credentials)));
}
