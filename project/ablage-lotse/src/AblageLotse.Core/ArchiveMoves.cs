namespace AblageLotse.Core;

public sealed record ArchiveMove(string Source, string Destination);

public static class ArchiveMoves
{
    public static ArchiveMove[] Plan(IEnumerable<string> sources, string targetFolder)
    {
        targetFolder = ValidatePath(targetFolder);
        var paths = sources.Select(ValidatePath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (paths.Any(ArchiveAreas.IsArea)) throw new InvalidDataException("Hauptthemen können nicht in andere Ordner verschoben werden.");
        if (paths.Any(p => targetFolder.Equals(p, StringComparison.OrdinalIgnoreCase) || targetFolder.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Ein Ordner kann nicht in sich selbst oder einen eigenen Unterordner verschoben werden.");
        var plan = paths.Where(p => !paths.Any(other => p.StartsWith(other + "/", StringComparison.OrdinalIgnoreCase)))
            .Where(p => !ArchiveBrowser.Parent(p).Equals(targetFolder, StringComparison.OrdinalIgnoreCase))
            .Select(p => new ArchiveMove(p, targetFolder + "/" + p[(p.LastIndexOf('/') + 1)..])).ToArray();
        if (plan.Select(p => p.Destination).Distinct(StringComparer.OrdinalIgnoreCase).Count() != plan.Length)
            throw new IOException("Mehrere ausgewählte Einträge haben denselben Namen. Bitte einzeln verschieben.");
        return plan;
    }

    private static string ValidatePath(string path)
    {
        path = ArchiveBrowser.ValidateFolder(path);
        RuleEngine.ValidateFolder(path);
        if (path.Length == 0 || path.Split('/').Any(p => p.Equals(".git", StringComparison.OrdinalIgnoreCase) || p.StartsWith(".ablagelotse-", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Bitte einen Eintrag und einen Zielordner innerhalb der Archivbereiche wählen.");
        return path;
    }
}
