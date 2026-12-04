using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;
using AblageLotse.Core;

namespace AblageLotse.App;

/// <summary>Übersetzt Schaltflächen, Menüs und Tasten in Aktionen.</summary>
public partial class MainWindow
{
    private ArchiveEntry? contextEntry;
    internal string ContextFolder { get; private set; } = "";

    /// <summary>Die Sitzung, sofern gerade eine Aktion möglich ist.</summary>
    private ArchiveSession? Idle => Operations.IsRunning ? null : Session;

    // Öffnen und Vorschau
    internal void ActivateEntry()
    {
        if (Idle is not { } session) return;
        if (FileGrid.SelectedItem is ArchiveEntry { IsDirectory: true } folder) Navigate(folder.RelativePath);
        else if (FileGrid.SelectedItem is ArchiveEntry { File: { } file } && TextDocument.CanEdit(file.RelativePath, file.Size)) editors.Open(session.Repository, file);
        else OpenSelected();
    }
    private void OpenSelected()
    {
        if (Idle is { } session && Selected is { } file) ExternalPrograms.TryOpen(() => session.Repository.Resolve(file.RelativePath), this);
    }
    private void Open_Click(object sender, RoutedEventArgs e) => ActivateEntry();
    private void OpenExternal_Click(object sender, RoutedEventArgs e) => OpenSelected();
    private void File_DoubleClick(object sender, MouseButtonEventArgs e) { if (e.OriginalSource is DependencyObject node && VisualTree.FindParent<DataGridRow>(node) != null) ActivateEntry(); }
    private void ContextOpen_Click(object sender, RoutedEventArgs e) { if (contextEntry is { IsDirectory: true } folder) Navigate(folder.RelativePath); else ActivateEntry(); }
    private void ContextReveal_Click(object sender, RoutedEventArgs e)
    {
        if (Session is { } session && contextEntry is { } entry) ExternalPrograms.Reveal(() => session.Repository.Resolve(entry.RelativePath), this);
    }
    private void Preview_Click(object sender, RoutedEventArgs e)
    {
        if (Idle is { } session && Selected is { } file) new PreviewWindow(file.Name, session.Repository.Resolve(file.RelativePath), file.Size) { Owner = this }.ShowDialog();
    }

    // Ordner und Ablagen
    private async void NewFolder_Click(object sender, RoutedEventArgs e) => await AskNewFolderAsync(CurrentFolder, CurrentFolder.Length == 0);
    private async void NewCollection_Click(object sender, RoutedEventArgs e) => await AskNewFolderAsync("", true);
    private async void NewFolderMenu_Click(object sender, RoutedEventArgs e) => await AskNewFolderAsync(ContextFolder);
    private async Task AskNewFolderAsync(string parent, bool newCollection = false)
    {
        if (Idle is not { } session) return;
        var dialog = new NewFolderWindow(session.Folders, parent, newCollection) { Owner = this };
        if (dialog.ShowDialog() == true) await CreateFolderAsync(dialog.ParentFolder, dialog.FolderName, dialog.WithSubfolders);
    }
    internal async Task CreateFolderAsync(string parent, string name, bool withSubfolders = false)
    {
        if (Idle == null || await Entries!.CreateFolderAsync(parent, name, withSubfolders) is not { } created) return;
        Navigate(parent); SelectEntry(created); FileGrid.Focus();
        ShowNameHint(name);
    }
    /// <summary>Einmaliger, wegklickbarer Hinweis auf Statuswörter im Ordnernamen; er sperrt nichts.</summary>
    internal void ShowNameHint(string name)
    {
        if (settings.NameHintDismissed || ArchiveAreas.StatusWord(name) is not { } word) return;
        NameHintText.Text = $"Tipp: „{word}“ beschreibt einen Stand, der sich ändert. Ordner nach Inhalt benannt, etwa „Spielideen“ statt „Spiele (offen)“, bleiben dauerhaft passend.";
        NameHint.Visibility = Visibility.Visible;
    }
    private void NameHint_Click(object sender, RoutedEventArgs e)
    {
        NameHint.Visibility = Visibility.Collapsed;
        settings = settings with { NameHintDismissed = true };
        try { SettingsStore.Save(settings); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { SetStatus("Einstellung konnte nicht gespeichert werden: " + ex.Message); }
    }
    private async void RestoreCollections_Click(object sender, RoutedEventArgs e)
    {
        if (Idle is not { } session || await AreaCommands!.FindDeletedAsync() is not { } deleted || disposed || Session != session) return;
        var dialog = new RestoreCollectionWindow(session.Repository, deleted, session.Rules) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.SelectedArea is { } area) await RestoreCollectionAsync(area, dialog.TargetName, dialog.IncludeUntracked);
    }
    internal async Task<string?> RestoreCollectionAsync(WindowsRecycleBin.DeletedArea area, string name, bool includeUntracked = false)
    {
        var restored = await AreaCommands!.RestoreAsync(area, name, includeUntracked);
        if (restored != null && !disposed) { Navigate(""); SelectEntry(restored); }
        return restored;
    }
    private async void DeleteCollection_Click(object sender, RoutedEventArgs e) { if (contextEntry is { IsDirectory: true } entry && FileGrid.SelectedItems.Count == 1) await AskDeleteAreaAsync(entry.RelativePath); }
    private async Task AskDeleteAreaAsync(string area)
    {
        if (Idle == null || CurrentFolder.Length != 0 || await AreaCommands!.InspectAsync(area) is not { } plan || disposed) return;
        if (new DeleteCollectionWindow(plan) { Owner = this }.ShowDialog() == true) await AreaCommands.DeleteAsync(plan);
    }

    // Einträge
    private async void Rename_Click(object sender, RoutedEventArgs e)
    {
        if (Idle == null || contextEntry is not { } entry || TextPrompt.Ask(this, "Umbenennen", "Neuer Name:", entry.Name) is not { } name) return;
        if (await Entries!.RenameAsync(entry.RelativePath, name) is { } renamed) { SelectEntry(renamed); if (entry.IsDirectory) ShowNameHint(name); }
    }
    private async void Delete_Click(object sender, RoutedEventArgs e) => await DeleteSelectionAsync();
    private async Task DeleteSelectionAsync()
    {
        var chosen = FileGrid.SelectedItems.Cast<ArchiveEntry>().ToArray();
        if (Idle == null || chosen.Length == 0) return;
        if (chosen.Any(e => ArchiveAreas.IsArea(e.RelativePath)))
        {
            if (chosen.Length == 1 && ArchiveRepository.CanDeleteArea(chosen[0].RelativePath)) await AskDeleteAreaAsync(chosen[0].RelativePath);
            else SetStatus("Eingang und Archiv bleiben erhalten. Eigene Ablagen bitte einzeln löschen.");
            return;
        }
        var question = chosen.Length > 1 ? $"{chosen.Length} Einträge in den Papierkorb verschieben?"
            : chosen[0].IsDirectory ? $"Ordner „{chosen[0].Name}“ mit {chosen[0].ContentLabel} in den Papierkorb verschieben?" : null;
        if (question == null || ((IUserPrompts)this).Confirm(question, "Löschen")) await Entries!.RecycleAsync(chosen.Select(e => e.RelativePath).ToArray());
    }
    internal async Task MoveDroppedAsync(string[] paths, string folder)
    {
        if (Idle != null && await Entries!.MoveAsync(paths, folder) > 0) SearchBox.Text = "";
    }
    private async void Assign_Click(object sender, RoutedEventArgs e)
    {
        if (Idle is not { } session || Selected is not { } file) return;
        var chosen = FileGrid.SelectedItems.Cast<ArchiveEntry>().Where(entry => entry.File != null).Select(entry => entry.File!).ToArray();
        var dialog = new AssignmentWindow(file, session.Folders.ToArray(), chosen.Length) { Owner = this };
        if (dialog.ShowDialog() == true) await Entries!.AssignAsync(chosen, dialog.Area, dialog.Folder, dialog.Remember ? dialog.Keyword : null);
    }
    private async void UseTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (Idle is not { } session || Selected is not { } template || FileGrid.SelectedItems.Count != 1) return;
        string? start;
        try { start = session.Repository.Resolve(ArchiveAreas.CopyStartFolder(CurrentFolder)); }
        catch (Exception ex) when (ex is InvalidDataException or IOException) { start = null; }
        var picker = new SaveFileDialog
        {
            Title = "Kopie speichern", FileName = Path.GetFileNameWithoutExtension(template.Name) + " - Kopie" + Path.GetExtension(template.Name),
            DefaultExt = Path.GetExtension(template.Name), AddExtension = true, CheckPathExists = true, OverwritePrompt = false, Filter = "Alle Dateien (*.*)|*.*",
            InitialDirectory = start != null && Directory.Exists(start) ? start : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (picker.ShowDialog(this) == true) await CreateTemplateCopyAsync(template, picker.FileName);
    }
    internal async Task CreateTemplateCopyAsync(ArchiveFile template, string destination)
    {
        lastCopy = null; OpenCopyButton.Visibility = Visibility.Collapsed;
        if (!await Entries!.CopyTemplateAsync(template, destination)) return;
        lastCopy = destination; OpenCopyButton.Visibility = Visibility.Visible;
    }
    private void OpenCopy_Click(object sender, RoutedEventArgs e) { if (lastCopy is { } copy && !Operations.IsRunning) ExternalPrograms.TryOpen(() => copy, this); }

    private void Favorite_Click(object sender, RoutedEventArgs e) => ToggleFavorites();
    internal void ToggleFavorites()
    {
        var chosen = SelectedPaths();
        if (Idle == null || chosen.Length == 0) return;
        Entries!.ToggleFavorites(chosen); FilterFiles();
    }
    private async void Versions_Click(object sender, RoutedEventArgs e)
    {
        if (Idle is not { } session || Selected is not { } file || await Entries!.FindVersionsAsync(file) is not { } versions || disposed || Session != session) return;
        var window = new VersionsWindow(file.RelativePath, versions, session.Git.ReadVersionAsync) { Owner = this };
        if (window.ShowDialog() != true || window is not { Selected: { } version, SelectedContent: { } content }) return;
        if (window.Result == VersionsWindow.Choice.Restore) { await Entries.RestoreVersionAsync(file.RelativePath, version, content); return; }
        var picker = new SaveFileDialog
        {
            Title = "Fassung als Kopie speichern", Filter = "Alle Dateien (*.*)|*.*", OverwritePrompt = false, CheckPathExists = true, InitialDirectory = Path.GetDirectoryName(file.FullPath) ?? "",
            FileName = $"{Path.GetFileNameWithoutExtension(file.Name)} (Fassung {version.Date.ToLocalTime():yyyy-MM-dd HH-mm}){Path.GetExtension(file.Name)}"
        };
        if (picker.ShowDialog(this) == true) await Entries.SaveVersionCopyAsync(picker.FileName, content);
    }
    private async void Undo_Click(object sender, RoutedEventArgs e) => await UndoAsync();
    internal Task UndoAsync() => Entries?.UndoAsync() ?? Task.CompletedTask;

    // Übernehmen, Eingang und überwachte Ordner
    private async void ImportFiles_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Title = "Dateien ins Archiv übernehmen", Multiselect = true, Filter = "Alle Dateien (*.*)|*.*" };
        if (picker.ShowDialog(this) == true) await ImportAsync(picker.FileNames);
    }
    private async void ImportFolder_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Zusammengehörigen Ordner übernehmen" };
        if (picker.ShowDialog(this) == true) await ImportAsync([picker.FolderName]);
    }
    internal async Task ImportAsync(string[] paths, bool showReport = true)
    {
        if (Session == null) { SetStatus("Bitte zuerst den lokalen Archivordner verbinden."); return; }
        if (Idle != null) await Imports!.ImportAsync(paths, CurrentFolder, showReport);
    }
    private async void SortInbox_Click(object sender, RoutedEventArgs e)
    {
        if (Idle is not { } session) return;
        var entries = session.InboxEntries();
        if (entries.Count == 0) { SetStatus("Der Eingang ist leer."); return; }
        var window = new InboxWindow(entries, session.Folders, session.Rules.Rules, session.Search.TextFor) { Owner = this };
        if (window.ShowDialog() == true) await Imports!.SortInboxAsync(window.Moves, window.ChangedRules);
    }
    private async void Watched_Click(object sender, RoutedEventArgs e)
    {
        if (Session == null) { SetStatus("Bitte zuerst den Archivordner verbinden."); return; }
        if (Idle is not { } session) return;
        await session.RefreshWatchedAsync();
        if (disposed || Session != session || Operations.IsRunning) return;
        var window = new WatchedFoldersWindow(session.Watched, session.NewFiles) { Owner = this };
        if (window.ShowDialog() == true) await Imports!.ImportWatchedAsync(window.Selected);
        await session.RefreshWatchedAsync();
    }

    // Archiv, Zuordnungen und GitHub
    private async void ChooseRepository_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Lokalen Git-Klon des Datenarchivs auswählen", InitialDirectory = Session?.Repository.Root ?? "" };
        if (picker.ShowDialog(this) != true) return;
        try { await ConnectAsync(picker.FolderName); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppMessage.Show(this, ex.Message, "Archiv verbinden"); }
    }
    private async void Rules_Click(object sender, RoutedEventArgs e)
    {
        if (Idle is not { } session) { SetStatus("Bitte zuerst einen Archivordner verbinden."); return; }
        var editor = new RulesWindow(session.Rules.Rules, session.Folders) { Owner = this };
        if (editor.ShowDialog() != true) return;
        try { session.ReplaceRules(editor.SavedRules); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AppMessage.Show(this, ex.Message, "Regeln speichern"); return; }
        if (!editor.InspectExisting) { SetStatus("Zuordnungen gespeichert."); return; }
        var proposals = session.Files.Select(f => new MoveProposal(f, session.Rules.Decide(f.Name, session.Search.TextFor(f))))
            .Where(p => !p.Decision.NeedsReview && ArchiveBrowser.Parent(p.File.RelativePath) != p.Decision.RelativeFolder).ToArray();
        if (proposals.Length == 0) { SetStatus("Keine eindeutigen Verschiebevorschläge für den vorhandenen Bestand."); return; }
        var review = new ProposalsWindow(proposals) { Owner = this };
        if (review.ShowDialog() == true) await Entries!.ApplyProposalsAsync(review.Accepted);
    }
    private async void Sync_Click(object sender, RoutedEventArgs e)
    {
        if (Session == null) SetStatus("Bitte zuerst den Archivordner verbinden.");
        else if (Idle != null) await Entries!.SyncAsync();
    }
    private void Cancel_Click(object sender, RoutedEventArgs e) => Operations.Cancel();

    // Zwischenablage
    private void CopyFiles_Click(object sender, RoutedEventArgs e) => CopySelection();
    private void CopySelection()
    {
        if (Idle is not { } session) return;
        try
        {
            var list = new StringCollection(); list.AddRange(SelectedPaths().Select(session.Repository.Resolve).ToArray());
            if (list.Count == 0) return;
            Clipboard.SetFileDropList(list);
            SetStatus(list.Count == 1 ? "Kopiert. Im Explorer oder in einem Programm einfügen." : $"{list.Count} Einträge kopiert.");
        }
        catch (Exception ex) when (ex is ExternalException or IOException) { SetStatus("Die Zwischenablage ist gerade nicht verfügbar."); }
    }
    private async void PasteFiles_Click(object sender, RoutedEventArgs e) => await PasteAsync();
    private async Task PasteAsync()
    {
        if (Idle == null) return;
        string[] paths;
        try { paths = Clipboard.ContainsFileDropList() ? Clipboard.GetFileDropList().Cast<string>().ToArray() : []; }
        catch (ExternalException) { SetStatus("Die Zwischenablage ist gerade nicht verfügbar."); return; }
        if (paths.Length == 0) SetStatus("Die Zwischenablage enthält keine Dateien."); else await ImportAsync(paths);
    }

    // Tasten und Kontextmenü
    private async void HandleFileKeys(object sender, KeyEventArgs e)
    {
        // Textfelder behalten ihre eigenen Bearbeitungstasten.
        if (Operations.IsRunning || Keyboard.FocusedElement is TextBoxBase) return;
        bool control = Keyboard.Modifiers == ModifierKeys.Control, list = FileGrid.IsKeyboardFocusWithin;
        Func<Task>? action = e.Key switch
        {
            Key.Z when control => UndoAsync,
            Key.V when control => PasteAsync,
            Key.C when control && list => () => { CopySelection(); return Task.CompletedTask; },
            Key.D when control && list => () => { ToggleFavorites(); return Task.CompletedTask; },
            Key.Delete when Keyboard.Modifiers == ModifierKeys.None && list => DeleteSelectionAsync,
            _ => null
        };
        if (action == null) return;
        e.Handled = true; await action();
    }
    private void File_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F2 && !Operations.IsRunning) { PrepareFolderContext(FileGrid.SelectedItem as ArchiveEntry); Rename_Click(this, new RoutedEventArgs()); }
        else if (e.Key == Key.Enter) ActivateEntry();
        else if (e.Key == Key.Back && !Operations.IsRunning) GoBack();
        else return;
        e.Handled = true;
    }
    private void FileGrid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (Idle == null) e.Handled = true;
        else if (e.CursorLeft < 0) PrepareFolderContext(FileGrid.SelectedItem as ArchiveEntry);
    }
    private void FileGrid_RightButtonDown(object sender, MouseButtonEventArgs e) =>
        PrepareFolderContext(e.OriginalSource is DependencyObject node ? VisualTree.FindParent<DataGridRow>(node)?.Item as ArchiveEntry : null);

    /// <summary>Das Menü zeigt nur, was an dieser Stelle tatsächlich möglich ist.</summary>
    internal void PrepareFolderContext(ArchiveEntry? entry)
    {
        static Visibility When(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;
        contextEntry = entry;
        if (entry != null && !FileGrid.SelectedItems.Contains(entry)) FileGrid.SelectedItem = entry;
        bool overview = CurrentFolder.Length == 0, folder = entry is { IsDirectory: true }, file = entry?.File != null, single = FileGrid.SelectedItems.Count == 1;
        ContextFolder = folder ? entry!.RelativePath : entry != null ? ArchiveBrowser.Parent(entry.RelativePath) : CurrentFolder;
        NewCollectionMenuItem.Visibility = RestoreCollectionsMenuItem.Visibility = When(overview);
        NewFolderMenuItem.Visibility = When(!overview || folder); NewFolderMenuItem.Header = folder ? "Neuer Unterordner …" : "Neuer Ordner …";
        RenameMenuItem.Visibility = ContextOpen.Visibility = ContextReveal.Visibility = ContextCopyFiles.Visibility = ContextFavorite.Visibility = When(entry != null);
        RenameMenuItem.IsEnabled = entry != null && entry.RelativePath is not "Eingang" and not "Archiv" && single;
        DeleteCollectionMenuItem.Visibility = When(overview && folder && ArchiveRepository.CanDeleteArea(entry!.RelativePath)); DeleteCollectionMenuItem.IsEnabled = single;
        ContextDelete.Visibility = When(entry != null && !ArchiveAreas.IsArea(entry.RelativePath));
        ContextVersions.Visibility = ContextAssign.Visibility = ContextCopy.Visibility = ContextExternal.Visibility = When(file);
        ContextOpen.IsEnabled = entry != null;
        ContextOpen.Header = entry?.File is { } document && TextDocument.CanEdit(document.RelativePath, document.Size) ? "Bearbeiten" : "Öffnen";
        var chosen = SelectedPaths();
        ContextFavorite.Header = Session != null && chosen.Length > 0 && chosen.All(Session.Favorites.Contains) ? "Aus Favoriten entfernen" : "Zu Favoriten (Strg + D)";
        ContextUndo.Visibility = When(Session?.Undo.CanUndo == true);
    }
}
