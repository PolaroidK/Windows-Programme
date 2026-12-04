using AblageLotse.Core;

namespace AblageLotse.App;

/// <summary>Dateien übernehmen, den Eingang einsortieren und überwachte Ordner abarbeiten.</summary>
internal sealed class ImportActions(ActionContext context)
{
    private const int MaxFiles = 10_000;
    private ArchiveSession Session => context.Session;
    private ArchiveRepository Repository => context.Repository;
    private IUserPrompts Prompts => context.Prompts;

    /// <param name="folder">Ausdrückliches Ziel; leer oder Eingang verwendet die gemerkten Zuordnungen.</param>
    public async Task<IReadOnlyList<ImportResult>> ImportAsync(string[] paths, string folder, bool showReport = true)
    {
        var report = new List<ImportResult>();
        await context.Operations.RunAsync(async token =>
        {
            var batch = await Task.Run(() => Expand(paths, token), token);
            var catalog = await Task.Run(() => new ImportCatalog(Repository.Scan(token)), token);
            var images = ProposeImageFolder(batch, folder);
            int done = 0;
            try
            {
                foreach (var (source, relative) in batch)
                {
                    token.ThrowIfCancellationRequested();
                    Prompts.SetStatus($"Übernahme {++done}/{batch.Length}: {Path.GetFileName(source)}");
                    var target = images is { } proposal && proposal.Sources.Contains(source) ? proposal.Folder : folder;
                    try { report.Add(await ImportOneAsync(source, relative, target, catalog, token)); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { report.Add(new(source, "", ex.Message, false)); }
                }
            }
            finally { if (showReport && report.Count > 0 && !Session.IsDisposed) Prompts.ShowReport(report); }
            Prompts.SetStatus($"Übernahme abgeschlossen: {report.Count(r => r.Success && !r.Duplicate)} neu, {report.Count(r => r.Duplicate)} bereits vorhanden, {report.Count(r => !r.Success)} offen.");
        });
        return report;
    }

    /// <summary>Schlägt einzelne Bilddateien sichtbar für den Unterordner „Bilder“ des Ziels vor; übernommen wird nur nach Bestätigung.</summary>
    private (string Folder, HashSet<string> Sources)? ProposeImageFolder((string Source, string Relative)[] batch, string folder)
    {
        bool Exists(string path) { try { return Directory.Exists(Repository.Resolve(path)); } catch (InvalidDataException) { return false; } }
        if (ArchiveAreas.ImageFolderFor(folder, Exists) is not { } target) return null;
        var images = batch.Where(item => !item.Relative.Contains(Path.DirectorySeparatorChar) && !item.Relative.Contains('/') && FileFormats.Images.Contains(Path.GetExtension(item.Source)))
            .Select(item => item.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (images.Count == 0) return null;
        var names = string.Join("\n", images.Take(8).Select(path => "• " + Path.GetFileName(path))) + (images.Count > 8 ? $"\n• und {images.Count - 8} weitere" : "");
        var question = (images.Count == 1 ? "Dieses Bild" : $"Diese {images.Count} Bilder") + $" in „{ArchiveBrowser.FriendlyPath(target)}“ ablegen statt in „{ArchiveBrowser.FriendlyPath(folder)}“?\n\n" + names +
            "\n\nMit „Nein“ landen sie wie gewählt im geöffneten Ordner.";
        return Prompts.Confirm(question, "Bilder ablegen") ? (target, images) : null;
    }

    private static (string Source, string Relative)[] Expand(string[] paths, CancellationToken token)
    {
        var batch = paths.SelectMany(path => Directory.Exists(path)
            ? ArchiveRepository.EnumerateFiles(path, token).Select(f => (f, Path.Combine(Path.GetFileName(Path.TrimEndingDirectorySeparator(path)), Path.GetRelativePath(path, f))))
            : [(path, Path.GetFileName(path))]).Take(MaxFiles + 1).ToArray();
        if (batch.Length > MaxFiles) throw new InvalidOperationException("Bitte höchstens 10.000 Dateien pro Import auswählen.");
        return batch;
    }

    private async Task<ImportResult> ImportOneAsync(string source, string relative, string folder, ImportCatalog catalog, CancellationToken token)
    {
        bool sensitive = FileFormats.IsSensitive(source);
        if (sensitive && !Prompts.Confirm($"Die Datei „{Path.GetFileName(source)}“ kann Zugangsdaten oder Schlüssel enthalten. Als Original in dein privates Archiv übernehmen?", "Vertrauliche Datei"))
            return new(source, "", "Übernahme nicht bestätigt; Original unverändert.", false);
        var decision = await DecideAsync(source, relative, folder, sensitive, token);
        Task<ImportResult> Import(string name) => Task.Run(() => Repository.ImportAsync(source, decision, name, sensitive, token, catalog), token);
        try { return await Import(relative); }
        catch (IOException ex) when (ex.Message.StartsWith("Am Ziel", StringComparison.Ordinal))
        {
            var name = Prompts.AskName("Gleicher Dateiname", "Am Ziel liegt eine andere Datei. Einen neuen Dateinamen eingeben oder abbrechen:", Path.GetFileName(relative));
            return name == null ? new(source, "", "Namenskonflikt; Original erhalten.", false)
                : await Import(Path.Combine(Path.GetDirectoryName(relative) ?? "", ArchiveAreas.SafeName(Path.GetFileName(name))));
        }
    }

    private async Task<SortDecision> DecideAsync(string source, string relative, string folder, bool sensitive, CancellationToken token)
    {
        if (folder.Length > 0 && folder != "Eingang")
        {
            var parts = folder.Split('/');
            return new(parts[0], string.Join('/', parts.Skip(1)), "Im geöffneten Ordner abgelegt.");
        }
        bool bundled = relative.Contains(Path.DirectorySeparatorChar) || relative.Contains('/');
        // Zusammengehörige Ordner bleiben zusammen und werden nur nach ihrem Namen zugeordnet.
        if (bundled) return Session.Rules.Decide(relative.Replace('\\', '/').Split('/')[0]);
        if (sensitive || !Session.Rules.Rules.Any(r => r.Enabled)) return Session.Rules.Decide(relative);
        var content = await PreviewWorker.ReadAsync(source, token);
        return Session.Rules.Decide(relative, content.Searchable ? content.Text : "");
    }

    public Task SortInboxAsync(IReadOnlyList<(string Path, string Target)> requested, IReadOnlyList<SortRule>? changedRules, bool showReport = true) => context.Operations.RunAsync(async token =>
    {
        if (changedRules != null) Session.ReplaceRules(changedRules);
        var moves = new List<ArchiveMove>(); var failures = new List<ImportResult>();
        try
        {
            foreach (var (path, target) in requested)
            {
                token.ThrowIfCancellationRequested();
                Prompts.SetStatus($"Einsortieren {moves.Count + failures.Count + 1}/{requested.Count} …");
                // Ein einzelner Namenskonflikt hält die übrigen Einträge nicht auf.
                try
                {
                    foreach (var destination in await Task.Run(() => Repository.MoveEntriesAsync([path], target, token, createTarget: true), token)) moves.Add(new(path, destination));
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { failures.Add(new(path, target, ex.Message, false)); }
            }
        }
        finally { context.RecordMoves("Einsortieren", moves); }
        if (failures.Count > 0 && showReport) Prompts.ShowReport(failures);
        Prompts.SetStatus((moves.Count == 1 ? "1 Eintrag einsortiert." : $"{moves.Count} Einträge einsortiert.") + (failures.Count > 0 ? $" {failures.Count} bleiben im Eingang." : " Strg + Z macht es rückgängig."));
    });

    public async Task ImportWatchedAsync(IReadOnlyList<WatchedFile> chosen, bool showReport = true)
    {
        if (chosen.Count == 0) return;
        var report = await ImportAsync(chosen.Select(f => f.Path).ToArray(), "", showReport);
        // Nur tatsächlich übernommene Dateien gelten als erledigt; alles andere bleibt im Angebot.
        var done = report.Where(r => r.Success).Select(r => r.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        try { Session.Watched.MarkHandled(chosen.Where(f => done.Contains(f.Path))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Prompts.SetStatus("Übernommen, aber die Ordnerliste konnte nicht gespeichert werden: " + ex.Message); }
    }
}
