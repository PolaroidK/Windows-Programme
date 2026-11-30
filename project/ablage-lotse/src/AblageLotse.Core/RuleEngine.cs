using System.Text.Json;

namespace AblageLotse.Core;

public sealed class RuleEngine
{
    public List<SortRule> Rules { get; private set; } = [];

    public void Load(string path)
    {
        if (!File.Exists(path)) return;
        var saved = JsonSerializer.Deserialize<RuleFile>(File.ReadAllText(path)) ?? throw new InvalidDataException("Regeldatei ist leer.");
        if (saved.SchemaVersion != 1) throw new InvalidDataException("Unbekannte Version der Sortierregeln.");
        Rules = saved.Rules.Select(rule => {
            var target = ArchiveAreas.MigrateTarget(rule.Area + (rule.Folder.Length > 0 ? "/" + rule.Folder : ""));
            var parts = target.Split('/');
            return rule with { Area = parts[0], Folder = string.Join('/', parts.Skip(1)) };
        }).ToList();
        foreach (var rule in Rules) Validate(rule);
    }

    public void Save(string path)
    {
        foreach (var rule in Rules) Validate(rule);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        AtomicFiles.WriteText(path, JsonSerializer.Serialize(new RuleFile(1, Rules), new JsonSerializerOptions { WriteIndented = true }));
    }

    public void Remember(string keyword, string target)
    {
        target = ArchiveBrowser.ValidateFolder(target);
        var parts = target.Split('/');
        var rule = new SortRule { Name = keyword.Trim(), Match = keyword.Trim(), Area = parts[0], Folder = string.Join('/', parts.Skip(1)) };
        Validate(rule);
        Rules.RemoveAll(r => r.Match.Equals(rule.Match, StringComparison.OrdinalIgnoreCase));
        Rules.Add(rule);
    }

    public Guid PauseForDeletion(string area)
    {
        if (!ArchiveRepository.CanDeleteArea(area)) throw new InvalidDataException("Diese Ablage ist geschützt.");
        var batch = Guid.NewGuid();
        for (int i = 0; i < Rules.Count; i++)
        {
            var rule = Rules[i];
            if (rule.Enabled && rule.Area.Equals(area, StringComparison.OrdinalIgnoreCase))
                Rules[i] = rule with { Enabled = false, DeletionPause = new(batch, rule.Area, rule.Folder, rule.Name, rule.Match) };
        }
        return batch;
    }

    public bool ConfirmDeletion(Guid batch, string recycledPath)
    {
        bool changed = false;
        for (int i = 0; i < Rules.Count; i++)
            if (Rules[i].DeletionPause is { } pause && pause.Batch == batch)
            {
                Rules[i] = Rules[i] with { DeletionPause = pause with { RecycledPath = recycledPath } };
                changed = true;
            }
        return changed;
    }

    public int UntrackedForRestoration(string area) => Rules.Count(rule => !rule.Enabled &&
        rule.Area.Equals(area, StringComparison.OrdinalIgnoreCase) && rule.DeletionPause?.RecycledPath == null);

    public (int Activated, int Missing) RestoreDeletedArea(string area, string recycledPath, string restoredArea,
        Func<string, bool> targetExists, bool includeUntracked = false)
    {
        if (!ArchiveRepository.CanDeleteArea(area) || !ArchiveRepository.CanDeleteArea(restoredArea))
            throw new InvalidDataException("Bitte eine eigene Ablage als Wiederherstellungsziel verwenden.");
        int activated = 0, missing = 0;
        for (int i = 0; i < Rules.Count; i++)
        {
            var rule = Rules[i];
            if (rule.Enabled || !rule.Area.Equals(area, StringComparison.OrdinalIgnoreCase)) continue;
            var pause = rule.DeletionPause;
            bool tracked = pause != null && string.Equals(pause.RecycledPath, recycledPath, StringComparison.OrdinalIgnoreCase) &&
                rule.Area == pause.Area && rule.Folder == pause.Folder && rule.Name == pause.Name && rule.Match == pause.Match;
            bool untracked = includeUntracked && pause?.RecycledPath == null;
            if (!tracked && !untracked) continue;
            Validate(rule);
            var target = restoredArea + (rule.Folder.Length > 0 ? "/" + rule.Folder : "");
            bool available = targetExists(target);
            Rules[i] = rule with { Area = restoredArea, Enabled = available, DeletionPause = null };
            if (available) activated++; else missing++;
        }
        return (activated, missing);
    }

    public static void Validate(SortRule rule)
    {
        if (!ArchiveAreas.IsArea(rule.Area)) throw new InvalidDataException("Die Regel benötigt einen gültigen Archivbereich.");
        if (string.IsNullOrWhiteSpace(rule.Match)) throw new InvalidDataException("Ein Suchbegriff für die Regel fehlt.");
        ValidateFolder(rule.Folder);
    }

    public static void ValidateFolder(string folder)
    {
        if (Path.IsPathRooted(folder) || folder.Split('/', '\\').Any(p => p is "." or ".." || (p.Length > 0 && p != ArchiveAreas.SafeName(p))))
            throw new InvalidDataException("Bitte gültige Ordnernamen ohne übergeordnete Pfadbestandteile verwenden.");
    }

    public SortDecision Decide(string name, string content = "")
    {
        var custom = Rules.Where(r => r.Enabled && (name + "\n" + content).Contains(r.Match, StringComparison.OrdinalIgnoreCase)).ToArray();
        var targets = custom.Select(r => r.Area + "/" + r.Folder.TrimEnd('/')).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (targets.Length > 1) return new("Eingang", "", "Mehrere gemerkte Zuordnungen passen. Bitte ein Ziel wählen.", true);
        if (custom.Length > 0) return new(custom[0].Area, custom[0].Folder, $"Gemerkte Zuordnung: {custom[0].Name}");
        return new("Eingang", "", "Noch keine passende Zuordnung. Im Eingang abgelegt.", true);
    }

    private sealed record RuleFile(int SchemaVersion, List<SortRule> Rules);
}
