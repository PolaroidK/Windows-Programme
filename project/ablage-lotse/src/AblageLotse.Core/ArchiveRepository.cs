using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace AblageLotse.Core;

public sealed partial class ArchiveRepository
{
    public string Root { get; }
    public string[] Areas => ArchiveAreas.ForRoot(Root);
    private const string FolderMarkerName = ".ablagelotse-folder";
    private readonly SemaphoreSlim mutation = new(1, 1);
    public ArchiveRepository(string root)
    {
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (!Directory.Exists(Root) || (!Directory.Exists(Path.Combine(Root, ".git")) && !File.Exists(Path.Combine(Root, ".git"))))
            throw new InvalidDataException("Bitte den Stamm eines vorhandenen Git-Klons auswählen.");
        AssertNoLinks(Root);
        if (IsProgramRepository(Root))
            throw new InvalidDataException("Dieses Repository enthält den Programmcode. Bitte den separaten privaten Datenarchiv-Klon auswählen.");
    }

    public static bool IsProgramRepository(string root) =>
        File.Exists(Path.Combine(root, "project", "src", "AblageLotse.App", "AblageLotse.App.csproj")) &&
        File.Exists(Path.Combine(root, "project", "src", "AblageLotse.Core", "AblageLotse.Core.csproj"));

    public string Resolve(string relative)
    {
        if (!ArchiveAreas.IsArea(relative) && !ArchiveAreas.IsArchivePath(relative)) throw new InvalidDataException("Ziel liegt außerhalb der Ablage.");
        var full = Path.GetFullPath(Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Ziel liegt außerhalb des Archivs.");
        AssertNoLinks(full);
        var relativeAgain = Path.GetRelativePath(Root, full);
        if (!ArchiveAreas.IsArea(relativeAgain) && !ArchiveAreas.IsArchivePath(relativeAgain)) throw new InvalidDataException("Ungültiger Archivpfad.");
        return full;
    }

    public static void AssertNoLinks(string path)
    {
        for (var current = Path.GetFullPath(path); !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Verknüpfte Dateien und Verzeichnisse werden zum Schutz der Pfadgrenzen nicht verarbeitet.");
    }

    public static void ValidateNewFolderName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name != ArchiveAreas.SafeName(name) ||
            name.Equals(".git", StringComparison.OrdinalIgnoreCase) || name.StartsWith(".ablagelotse-", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Bitte einen gültigen Ordnernamen ohne Pfadzeichen oder reservierte Namen eingeben.");
    }

    public static bool CanDeleteArea(string area) => ArchiveAreas.IsArea(area) &&
        !area.Equals("Eingang", StringComparison.OrdinalIgnoreCase) && !area.Equals("Archiv", StringComparison.OrdinalIgnoreCase);

    public sealed record AreaDeletion(string Area, int FileCount, int FolderCount, string Fingerprint);

    public AreaDeletion InspectAreaDeletion(string area, CancellationToken cancellation = default)
    {
        if (!CanDeleteArea(area)) throw new InvalidDataException("Bitte eine eigene Ablage in der Übersicht auswählen. Eingang und Archiv bleiben erhalten.");
        var path = Resolve(area);
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException("Die Ablage ist nicht mehr vorhanden.");
        var entries = new List<string>();
        var pending = new Stack<string>(); pending.Push(path);
        while (pending.TryPop(out var directoryPath))
        {
            AssertNoLinks(directoryPath);
            foreach (var entry in Directory.EnumerateFileSystemEntries(directoryPath))
            {
                cancellation.ThrowIfCancellationRequested(); AssertNoLinks(entry);
                if (Path.GetFileName(entry).Equals(".git", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Die Ablage enthält ein eingebettetes Git-Repository und wird nicht gelöscht.");
                entries.Add(entry);
                if (Directory.Exists(entry)) pending.Push(entry);
            }
        }
        var snapshot = new System.Text.StringBuilder();
        int files = 0, folders = 0;
        snapshot.Append(Directory.GetCreationTimeUtc(path).Ticks).Append('\n');
        foreach (var entry in entries.Order(StringComparer.Ordinal))
        {
            cancellation.ThrowIfCancellationRequested(); AssertNoLinks(entry);
            var attributes = File.GetAttributes(entry);
            bool directory = (attributes & FileAttributes.Directory) != 0;
            if (directory) folders++;
            else if (!Path.GetFileName(entry).StartsWith(".ablagelotse-", StringComparison.Ordinal)) files++;
            snapshot.Append(Path.GetRelativePath(path, entry)).Append('|').Append((int)attributes).Append('|')
                .Append(directory ? 0 : new FileInfo(entry).Length).Append('|').Append(File.GetLastWriteTimeUtc(entry).Ticks).Append('\n');
        }
        return new(area, files, folders, Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(snapshot.ToString()))));
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public async Task<WindowsRecycleBin.Receipt> RecycleAreaAsync(AreaDeletion confirmed, CancellationToken cancellation = default)
    {
        await mutation.WaitAsync(cancellation);
        try
        {
            if (InspectAreaDeletion(confirmed.Area, cancellation) != confirmed)
                throw new IOException("Der Inhalt der Ablage hat sich seit der Rückfrage geändert. Bitte die Aktion erneut aufrufen und prüfen.");
            cancellation.ThrowIfCancellationRequested();
            try { return await WindowsRecycleBin.RecycleAsync(Resolve(confirmed.Area), cancellation); }
            catch (System.Runtime.InteropServices.COMException ex)
            {
                throw new IOException("Windows konnte die Ablage nicht in den Papierkorb verschieben. Bitte offene Dateien schließen und Ablage sowie Papierkorb prüfen.", ex);
            }
        }
        finally { mutation.Release(); }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public async Task<string> RestoreAreaAsync(WindowsRecycleBin.DeletedArea selected, string name, CancellationToken cancellation = default)
    {
        ValidateNewFolderName(name);
        if (!CanDeleteArea(name)) throw new InvalidDataException("Bitte einen eigenen Ablagenamen wählen. Eingang, Archiv und Verwaltungsbereiche bleiben geschützt.");
        await mutation.WaitAsync(cancellation);
        try
        {
            var available = await WindowsRecycleBin.ListAreasAsync(Root, cancellation);
            var entry = available.FirstOrDefault(item => item.Receipt == selected.Receipt);
            if (entry == null) throw new IOException("Diese Ablage ist nicht mehr im Papierkorb verfügbar. Bitte die Liste erneut öffnen.");
            var target = Resolve(name);
            if (Directory.Exists(target) || File.Exists(target)) throw new IOException("Dieser Name ist bereits vergeben. Bitte einen anderen Namen für die Wiederherstellung wählen.");
            AssertNoLinks(entry.Receipt.RecycledPath);
            AssertMovableDirectory(entry.Receipt.RecycledPath, cancellation);
            cancellation.ThrowIfCancellationRequested();
            string restored;
            try { restored = await WindowsRecycleBin.RestoreAsync(entry.Receipt with { OriginalPath = target }, cancellation); }
            catch (System.Runtime.InteropServices.COMException ex) { throw new IOException("Windows konnte die Ablage nicht wiederherstellen. Bitte offene Dateien schließen und die Liste erneut öffnen.", ex); }
            var actualName = Path.GetFileName(restored);
            if (!Path.GetDirectoryName(restored)!.Equals(Root, StringComparison.OrdinalIgnoreCase) || !CanDeleteArea(actualName))
                throw new IOException("Windows hat einen unerwarteten Wiederherstellungsort gemeldet. Bitte die Ablage prüfen.");
            return actualName;
        }
        finally { mutation.Release(); }
    }

    public async Task<string> CreateFolderAsync(string parent, string name, CancellationToken cancellation = default)
    {
        parent = ArchiveBrowser.ValidateFolder(parent);
        if (parent.Length == 0 && !ArchiveAreas.IsArea(name)) throw new InvalidDataException("Dieser Name ist für die Programmverwaltung reserviert.");
        RuleEngine.ValidateFolder(parent);
        if (parent.Split('/').Any(p => p.Equals(".git", StringComparison.OrdinalIgnoreCase) || p.StartsWith(".ablagelotse-", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Bitte einen sichtbaren Archivordner als Ziel wählen.");
        ValidateNewFolderName(name);
        await mutation.WaitAsync(cancellation);
        string? temporary = null;
        try
        {
            var relative = parent.Length == 0 ? name : parent + "/" + name;
            var target = Resolve(relative);
            var parentPath = Path.GetDirectoryName(target)!;
            if (File.Exists(target) || Directory.Exists(target)) throw new IOException("Dieser Name ist bereits vergeben. Bitte einen anderen Ordnernamen wählen.");
            cancellation.ThrowIfCancellationRequested();
            // Git überträgt einen noch nie befüllten Hauptbereich nicht als leeren Ordner.
            if (parent.Length == 0 || ArchiveAreas.IsArea(parent)) Directory.CreateDirectory(parentPath);
            else if (!Directory.Exists(parentPath)) throw new DirectoryNotFoundException("Der Zielordner ist nicht mehr vorhanden. Bitte die Ansicht aktualisieren.");
            // Erst den vollständigen Ordner vorbereiten, dann ohne Überschreiben an das Ziel setzen.
            temporary = Path.Combine(Root, ".ablagelotse-new-folder-" + Guid.NewGuid().ToString("N") + ".partial");
            Directory.CreateDirectory(temporary);
            var marker = Path.Combine(temporary, FolderMarkerName);
            await File.WriteAllTextAsync(marker, "", cancellation);
            HideFolderMarker(marker);
            cancellation.ThrowIfCancellationRequested();
            AssertNoLinks(target);
            await MoveNewFolderAsync(temporary, target, cancellation);
            temporary = null;
            return relative;
        }
        finally
        {
            try
            {
                if (temporary != null && Directory.Exists(temporary))
                {
                    File.Delete(Path.Combine(temporary, FolderMarkerName));
                    Directory.Delete(temporary);
                }
            }
            finally { mutation.Release(); }
        }
    }

    private static async Task MoveNewFolderAsync(string source, string target, CancellationToken cancellation)
    {
        for (int attempt = 0; ; attempt++)
        {
            cancellation.ThrowIfCancellationRequested(); AssertNoLinks(source); AssertNoLinks(target);
            try { Directory.Move(source, target); return; }
            catch (IOException ex) when (attempt < 5 && (ex.HResult & 0xFFFF) is 5 or 32 or 33 &&
                Directory.Exists(source) && !Directory.Exists(target) && !File.Exists(target))
            {
                // Windows kann einen gerade angelegten Ordner kurz ohne Umbenennungsfreigabe geöffnet halten.
                await Task.Delay(50 * (1 << attempt), cancellation);
            }
        }
    }

    public IReadOnlyList<ArchiveFile> Scan(CancellationToken cancellation = default)
    {
        var files = new List<ArchiveFile>();
        foreach (var area in Areas)
        {
            string directory = Path.Combine(Root, area);
            if (!Directory.Exists(directory)) continue;
            foreach (var path in EnumerateFiles(directory, cancellation))
            {
                cancellation.ThrowIfCancellationRequested();
                var name = Path.GetFileName(path);
                if (name.StartsWith(".ablagelotse-", StringComparison.Ordinal))
                {
                    if (name == FolderMarkerName)
                    {
                        // Windows-Attribute werden von Git nicht übertragen. Auch alte und geklonte Marker nachführen.
                        try { HideFolderMarker(path); }
                        catch (IOException) { /* Ein fehlendes Anzeigeattribut blockiert nicht die Archivansicht. */ }
                        catch (UnauthorizedAccessException) { /* Schreibgeschützte Archive bleiben lesbar. */ }
                    }
                    continue;
                }
                try
                {
                    var info = new FileInfo(path);
                    files.Add(new(path, Path.GetRelativePath(Root, path).Replace('\\', '/'), area, info.Length, info.LastWriteTimeUtc));
                }
                catch (IOException) { /* Der nächste Abgleich erfasst parallel veränderte Dateien. */ }
            }
        }
        return files.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private static void HideFolderMarker(string path)
    {
        AssertNoLinks(path);
        var marker = new FileInfo(path);
        if (marker.Name == FolderMarkerName && marker.Length == 0 && (marker.Attributes & FileAttributes.Hidden) == 0)
            marker.Attributes |= FileAttributes.Hidden;
    }

    public static IEnumerable<string> EnumerateFiles(string directory, CancellationToken cancellation = default)
    {
        AssertNoLinks(directory);
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false, ReturnSpecialDirectories = false };
        foreach (var path in Directory.EnumerateFiles(directory, "*", options))
        {
            cancellation.ThrowIfCancellationRequested();
            if (Path.GetRelativePath(directory, path).Split(Path.DirectorySeparatorChar).Any(p => p.Equals(".git", StringComparison.OrdinalIgnoreCase))) continue;
            AssertNoLinks(path);
            yield return path;
        }
    }

    public IReadOnlyList<string> ScanDirectories(CancellationToken cancellation = default)
    {
        var directories = new List<string>();
        foreach (var area in Areas)
        {
            var root = Path.Combine(Root, area);
            if (!Directory.Exists(root)) continue;
            AssertNoLinks(root);
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            foreach (var directory in Directory.EnumerateDirectories(root, "*", options))
            {
                cancellation.ThrowIfCancellationRequested();
                var relative = Path.GetRelativePath(Root, directory).Replace('\\', '/');
                if (relative.Split('/').Any(p => p.Equals(".git", StringComparison.OrdinalIgnoreCase))) continue;
                AssertNoLinks(directory); directories.Add(relative);
            }
        }
        return directories;
    }

    public async Task<ImportResult> ImportAsync(string source, SortDecision decision, string? relativeName = null, bool allowSensitive = false, CancellationToken cancellation = default, ImportCatalog? catalog = null)
    {
        source = Path.GetFullPath(source);
        AssertNoLinks(source);
        if (FileFormats.IsSensitive(source) && !allowSensitive) throw new InvalidOperationException("Vertrauliche Datei benötigt eine ausdrückliche Übernahmebestätigung.");
        if (!File.Exists(source)) throw new FileNotFoundException("Quelldatei ist nicht mehr vorhanden.");
        RuleEngine.ValidateFolder(decision.Folder);
        if (!ArchiveAreas.IsArea(decision.Area)) throw new InvalidDataException("Ungültiges Thema.");
        var safeRelativeName = string.Join('/', (relativeName ?? Path.GetFileName(source)).Replace('\\', '/').Split('/').Select(ArchiveAreas.SafeName));
        await mutation.WaitAsync(cancellation);
        string? temporary = null;
        try
        {
            // Ein Archivinhalt wird über die Zuordnungsfunktion verschoben, niemals erneut importiert.
            if (source.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Diese Datei liegt bereits im Repository. Bitte in der Dateiliste zuordnen.");
            await using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var sourceHash = await SHA256.HashDataAsync(input, cancellation);
            input.Position = 0;
            catalog ??= new(Scan(cancellation));
            foreach (var file in catalog.Candidates(input.Length))
            {
                if (await SameHash(file.FullPath, sourceHash, cancellation))
                    return new(source, file.RelativePath, "Identischer Inhalt bereits vorhanden.", true, true);
            }
            var target = Resolve(decision.RelativeFolder + "/" + safeRelativeName);
            if (File.Exists(target)) throw new IOException("Am Ziel existiert bereits eine Datei mit anderem Inhalt. Bitte einen anderen Namen oder Ordner wählen.");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            AssertNoLinks(target);
            temporary = Path.Combine(Path.GetDirectoryName(target)!, $".ablagelotse-{Guid.NewGuid():N}.partial");
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await input.CopyToAsync(output, cancellation);
                await output.FlushAsync(cancellation);
            }
            if (!await SameHash(temporary, sourceHash, cancellation)) throw new IOException("Prüfsummenvergleich fehlgeschlagen. Original wurde erhalten.");
            cancellation.ThrowIfCancellationRequested();
            AssertNoLinks(target);
            File.Move(temporary, target);
            temporary = null;
            var imported = new FileInfo(target);
            catalog.Add(new(target, Path.GetRelativePath(Root, target).Replace('\\', '/'), decision.Area, imported.Length, imported.LastWriteTimeUtc));
            return new(source, Path.GetRelativePath(Root, target).Replace('\\', '/'), decision.Reason, true);
        }
        finally
        {
            if (temporary != null && File.Exists(temporary)) File.Delete(temporary);
            mutation.Release();
        }
    }

    public async Task CopyTemplateAsync(ArchiveFile file, string destination, CancellationToken cancellation = default)
    {
        if (!ArchiveAreas.IsArchivePath(file.RelativePath)) throw new InvalidDataException("Bitte eine Datei aus der Ablage auswählen.");
        var source = Resolve(file.RelativePath);
        if (!Path.IsPathFullyQualified(destination)) throw new InvalidDataException("Bitte einen vollständigen Zielpfad auswählen.");
        destination = Path.GetFullPath(destination);
        if (Path.GetFileName(destination) != ArchiveAreas.SafeName(Path.GetFileName(destination)))
            throw new InvalidDataException("Bitte einen gültigen Dateinamen für die Kopie wählen.");
        AssertNoLinks(destination);
        if (destination.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
            !ArchiveAreas.IsArchivePath(Path.GetRelativePath(Root, destination)))
            throw new InvalidDataException("Die Kopie gehört in einen Archivbereich oder einen Ordner außerhalb des Repositorys.");
        if (!Directory.Exists(Path.GetDirectoryName(destination))) throw new DirectoryNotFoundException("Der gewählte Zielordner ist nicht mehr vorhanden.");
        await mutation.WaitAsync(cancellation);
        string? temporary = null;
        try
        {
            if (File.Exists(destination) || Directory.Exists(destination)) throw new IOException("Am Ziel liegt bereits eine Datei oder ein Ordner. Bitte einen anderen Namen wählen.");
            await using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var hash = await SHA256.HashDataAsync(input, cancellation); input.Position = 0;
            temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".ablagelotse-{Guid.NewGuid():N}.partial");
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await input.CopyToAsync(output, cancellation); await output.FlushAsync(cancellation);
            }
            if (!await SameHash(temporary, hash, cancellation)) throw new IOException("Die Kopie konnte nicht vollständig geprüft werden. Die Vorlage bleibt erhalten.");
            cancellation.ThrowIfCancellationRequested(); AssertNoLinks(destination);
            File.Move(temporary, destination); temporary = null;
        }
        finally
        {
            if (temporary != null && File.Exists(temporary)) File.Delete(temporary);
            mutation.Release();
        }
    }

    public async Task<string> MoveAsync(ArchiveFile file, string area, string folder, CancellationToken cancellation = default)
    {
        RuleEngine.ValidateFolder(folder);
        if (!ArchiveAreas.IsArea(area)) throw new InvalidDataException("Ungültiges Thema.");
        await mutation.WaitAsync(cancellation);
        try
        {
            var source = Resolve(file.RelativePath);
            var relative = area + "/" + (string.IsNullOrEmpty(folder) ? "" : folder.TrimEnd('/', '\\') + "/") + ArchiveAreas.SafeName(file.Name);
            var target = Resolve(relative);
            if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase)) return file.RelativePath;
            if (File.Exists(target)) throw new IOException("Zieldatei existiert bereits. Es wird nichts überschrieben.");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            AssertNoLinks(target);
            File.Move(source, target);
            try { RewriteOverviewLinks(file.RelativePath, relative); }
            catch { File.Move(target, source); throw; }
            return relative;
        }
        finally { mutation.Release(); }
    }

    public Task<IReadOnlyList<string>> MoveEntriesAsync(IEnumerable<string> sources, string targetFolder, CancellationToken cancellation = default, bool createTarget = false)
    {
        targetFolder = ArchiveBrowser.ValidateFolder(targetFolder);
        var plan = ArchiveMoves.Plan(sources, targetFolder);
        return ExecuteMovesAsync(plan, targetFolder, cancellation, createTarget);
    }

    public async Task<string> RenameEntryAsync(string source, string name, CancellationToken cancellation = default)
    {
        source = ArchiveBrowser.ValidateFolder(source); ValidateNewFolderName(name);
        if (source.Length == 0 || source is "Eingang" or "Archiv") throw new InvalidDataException("Eingang und Archiv behalten ihre Namen.");
        var parent = ArchiveBrowser.Parent(source);
        if (parent.Length == 0 && !ArchiveAreas.IsArea(name)) throw new InvalidDataException("Dieser Name ist für die Verwaltung reserviert.");
        var destination = parent.Length == 0 ? name : parent + "/" + name;
        if (source.Equals(destination, StringComparison.Ordinal)) return source;
        if (source.Equals(destination, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Bitte einen anderen Namen wählen; eine reine Änderung der Großschreibung wird nicht übernommen.");
        await ExecuteMovesAsync([new(source, destination)], parent, cancellation);
        return destination;
    }

    private async Task<IReadOnlyList<string>> ExecuteMovesAsync(ArchiveMove[] plan, string targetFolder, CancellationToken cancellation, bool createTarget = false)
    {
        if (plan.Length == 0) return [];
        await mutation.WaitAsync(cancellation);
        var moved = new List<(ArchiveMove Move, bool Directory)>();
        try
        {
            var targetParent = Path.GetDirectoryName(Resolve(plan[0].Destination))!;
            if (!createTarget && !Directory.Exists(targetParent) && !ArchiveAreas.IsArea(targetFolder))
                throw new DirectoryNotFoundException("Der Zielordner ist nicht mehr vorhanden. Bitte die Ansicht aktualisieren.");
            // Den gesamten Auftrag vor der ersten Änderung prüfen. Ordner werden niemals zusammengeführt.
            foreach (var item in plan)
            {
                cancellation.ThrowIfCancellationRequested();
                var source = Resolve(item.Source); var target = Resolve(item.Destination);
                if (File.Exists(target) || Directory.Exists(target)) throw new IOException("Am Ziel ist „" + Path.GetFileName(target) + "“ bereits vorhanden. Bitte einen anderen Ordner wählen.");
                if (Directory.Exists(source)) AssertMovableDirectory(source, cancellation);
                else if (!File.Exists(source)) throw new FileNotFoundException("Ein ausgewählter Eintrag ist nicht mehr vorhanden. Bitte die Ansicht aktualisieren.");
            }
            cancellation.ThrowIfCancellationRequested();
            Directory.CreateDirectory(targetParent);
            foreach (var item in plan)
            {
                cancellation.ThrowIfCancellationRequested();
                var source = Resolve(item.Source); var target = Resolve(item.Destination);
                bool directory = Directory.Exists(source);
                if (directory) Directory.Move(source, target); else File.Move(source, target);
                moved.Add((item, directory));
            }
            RewriteOverviewLinks(plan);
            return plan.Select(p => p.Destination).ToArray();
        }
        catch (Exception failure)
        {
            var rollbackFailures = new List<Exception>();
            foreach (var item in moved.AsEnumerable().Reverse())
            {
                try
                {
                    var from = Resolve(item.Move.Destination); var to = Resolve(item.Move.Source);
                    if (item.Directory) Directory.Move(from, to); else File.Move(from, to);
                }
                catch (Exception ex) { rollbackFailures.Add(ex); }
            }
            if (rollbackFailures.Count > 0)
                throw new IOException("Das Verschieben konnte nicht vollständig zurückgenommen werden. Bitte Quell- und Zielordner prüfen.", new AggregateException(new[] { failure }.Concat(rollbackFailures)));
            if (failure is UnauthorizedAccessException) throw new IOException("Eine Datei ist gesperrt oder der Zugriff wurde verweigert. Bitte offene Dateien schließen und die Berechtigungen prüfen.", failure);
            throw;
        }
        finally { mutation.Release(); }
    }

    private static void AssertMovableDirectory(string root, CancellationToken cancellation)
    {
        var pending = new Stack<string>(); pending.Push(root);
        while (pending.TryPop(out var current))
            foreach (var entry in Directory.EnumerateFileSystemEntries(current))
            {
                cancellation.ThrowIfCancellationRequested();
                var attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Der Ordner enthält eine Verknüpfung. Bitte diese vor dem Verschieben entfernen.");
                if (Path.GetFileName(entry).Equals(".git", StringComparison.OrdinalIgnoreCase)) throw new IOException("Ein eingebettetes Git-Repository wird nicht verschoben.");
                if ((attributes & FileAttributes.Directory) != 0) pending.Push(entry);
            }
    }

    private void RewriteOverviewLinks(string oldRelative, string newRelative) => RewriteOverviewLinks([new(oldRelative, newRelative)]);

    private void RewriteOverviewLinks(IReadOnlyList<ArchiveMove> moves)
    {
        var mappings = moves.Select(m => (Old: Path.Combine(Root, m.Source.Replace('/', Path.DirectorySeparatorChar)), New: Path.Combine(Root, m.Destination.Replace('/', Path.DirectorySeparatorChar)))).ToArray();
        string Map(string path, bool reverse = false)
        {
            foreach (var mapping in mappings.OrderByDescending(m => (reverse ? m.New : m.Old).Length))
            {
                var from = reverse ? mapping.New : mapping.Old; var to = reverse ? mapping.Old : mapping.New;
                if (path.Equals(from, StringComparison.OrdinalIgnoreCase)) return to;
                if (path.StartsWith(from + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return to + path[from.Length..];
            }
            return path;
        }
        var paths = new List<string> { Path.Combine(Root, "README.md") };
        foreach (var area in Areas)
        {
            var dir = Path.Combine(Root, area);
            if (Directory.Exists(dir)) paths.AddRange(EnumerateFiles(dir).Where(p => Path.GetFileName(p).Equals("README.md", StringComparison.OrdinalIgnoreCase)));
        }
        var originals = new Dictionary<string, string>();
        try
        {
            foreach (var path in paths.Where(File.Exists))
            {
                var original = File.ReadAllText(path);
                var oldPath = Map(path, true);
                string rewritten = Regex.Replace(original, @"\]\(([^)]+)\)", m =>
                {
                    var link = m.Groups[1].Value;
                    if (link.Contains(':') || link.StartsWith('#')) return m.Value;
                    var pieces = link.Split('#', 2);
                    var destination = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(oldPath)!, Uri.UnescapeDataString(pieces[0])));
                    var relative = Path.GetRelativePath(Path.GetDirectoryName(path)!, Map(destination)).Replace('\\', '/');
                    if (relative.Equals(Path.GetRelativePath(Path.GetDirectoryName(oldPath)!, destination).Replace('\\', '/'), StringComparison.Ordinal)) return m.Value;
                    return "](" + string.Join('/', relative.Split('/').Select(Uri.EscapeDataString)) + (pieces.Length > 1 ? "#" + pieces[1] : "") + ")";
                }, RegexOptions.None, TimeSpan.FromSeconds(1));
                if (rewritten != original) { AtomicFiles.WriteText(path, rewritten); originals[path] = original; }
            }
        }
        catch
        {
            foreach (var pair in originals) AtomicFiles.WriteText(pair.Key, pair.Value);
            throw;
        }
    }

    private static async Task<bool> SameHash(string path, byte[] hash, CancellationToken cancellation)
    {
        AssertNoLinks(path);
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return (await SHA256.HashDataAsync(stream, cancellation)).SequenceEqual(hash);
    }

}
