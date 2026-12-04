using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AblageLotse.App;
using AblageLotse.Core;

namespace AblageLotse.UiTests;

/// <summary>Einziger Zugang der Prüfungen zum Hauptfenster.</summary>
internal abstract class MainWindowDriver(MainWindow window)
{
    protected readonly MainWindow main = window;
    protected ArchiveSession session => main.Session ?? throw new InvalidOperationException("Kein Testarchiv verbunden.");
    protected ArchiveRepository repository => session.Repository;
    protected RuleEngine rules => session.Rules;
    protected ContentSearchIndex searchIndex => session.Search;
    protected Favorites favorites => session.Favorites;
    protected WatchedFolders watched => session.Watched;
    protected UndoHistory undo => session.Undo;
    protected IReadOnlyList<ArchiveFile> files => session.Files;
    protected IReadOnlyList<string> directories => session.Directories;
    protected string[] areas => session.Areas;
    protected IReadOnlyList<WatchedFile> newFiles => session.NewFiles;
    protected SettingsStore settingsStore => main.SettingsStore;
    protected OperationRunner Operations => main.Operations;
    protected string currentFolder => main.CurrentFolder;
    protected string contextFolder => main.ContextFolder;
    protected ArchiveFile? selected => main.Selected;
    protected string? lastCopy => main.LastCopy;
    protected ArchiveDrag? activeDrag { get => main.Drag.Active; set => main.Drag.Active = value; }
    protected DependencyObject? dropHighlight => main.Drag.Highlighted;
    protected PreviewPane DetailsPreview => main.DetailsPreview;

    protected double FontSize => main.FontSize;
    protected Brush Foreground => main.Foreground;
    protected WindowStyle WindowStyle => main.WindowStyle;
    protected ControlTemplate Template => main.Template;
    protected object Content => main.Content;
    protected Dispatcher Dispatcher => main.Dispatcher;
    protected object FindResource(object key) => main.FindResource(key);
    protected void UpdateLayout() => main.UpdateLayout();
    protected static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject => VisualTree.Descendants<T>(root);
    protected static bool GetIsDropTarget(DependencyObject value) => EntryDragDrop.GetIsDropTarget(value);

    protected void Navigate(string folder) => main.Navigate(folder);
    protected void GoBack() => main.GoBack();
    protected void GoForward() => main.GoForward();
    protected void GoUp() => main.GoUp();
    protected void FilterFiles() => main.FilterFiles();
    protected string[] SelectedPaths() => main.SelectedPaths();
    protected void SetBusy(bool busy) => main.SetBusy(busy);
    protected void SetStatus(string text) => main.SetStatus(text);
    protected void PrepareFolderContext(ArchiveEntry? entry) => main.PrepareFolderContext(entry);
    protected void ActivateEntry() => main.ActivateEntry();
    protected void ToggleFavorites() => main.ToggleFavorites();
    protected (string? Folder, DependencyObject? Element) DropTarget(DependencyObject? node) => main.Drag.Target(node);
    protected IReadOnlyList<ArchiveEntry> InboxEntries() => session.InboxEntries();
    protected Task RefreshWatchedAsync() => session.RefreshWatchedAsync();
    protected async Task RefreshAndIndexAsync() { await session.RefreshAsync(); await session.IndexTask; }
    protected Task CreateFolderAsync(string parent, string name) => main.CreateFolderAsync(parent, name);
    protected Task CreateTemplateCopyAsync(ArchiveFile file, string destination) => main.CreateTemplateCopyAsync(file, destination);
    protected Task MoveDroppedEntriesAsync(string[] paths, string folder) => main.MoveDroppedAsync(paths, folder);
    protected Task RenameAsync(string source, string name) => main.Entries!.RenameAsync(source, name);
    protected Task RecycleAsync(string[] paths) => main.Entries!.RecycleAsync(paths);
    protected Task UndoAsync() => main.UndoAsync();
    protected Task RestoreVersionAsync(string path, FileVersion version, byte[] content) => main.Entries!.RestoreVersionAsync(path, version, content);
    protected Task<WindowsRecycleBin.Receipt?> DeleteCollectionAsync(ArchiveRepository.AreaDeletion plan) => main.AreaCommands!.DeleteAsync(plan);
    protected Task<string?> RestoreCollectionAsync(WindowsRecycleBin.DeletedArea area, string name) => main.RestoreCollectionAsync(area, name);

    protected void CaptureFrame(Window dialog, string name, int width, int height) =>
        Rendering.Save(Rendering.Prepare(dialog, width, height), width, height, Testarchiv.ImagePath(settingsStore.DirectoryPath, name));

    protected Image ArchiveBackground => main.ArchiveBackground;
    protected ListBox AreaList => main.AreaList;
    protected ListBoxItem FavoritesItem => main.FavoritesItem;
    protected Button RestoreCollectionsButton => main.RestoreCollectionsButton;
    protected TextBlock LocalGitLabel => main.LocalGitLabel;
    protected TextBlock RemoteGitLabel => main.RemoteGitLabel;
    protected Button SortInboxButton => main.SortInboxButton;
    protected TextBlock ViewTitle => main.ViewTitle;
    protected Button BackButton => main.BackButton;
    protected Button ForwardButton => main.ForwardButton;
    protected WrapPanel Breadcrumbs => main.Breadcrumbs;
    protected Grid WorkspaceSlot => main.WorkspaceSlot;
    protected Border WorkSurface => main.WorkSurface;
    protected Border SearchPanel => main.SearchPanel;
    protected Button SyncButton => main.SyncButton;
    protected TextBox SearchBox => main.SearchBox;
    protected ComboBox TypeFilter => main.TypeFilter;
    protected CheckBox SearchHere => main.SearchHere;
    protected Border ImportPanel => main.ImportPanel;
    protected Button NewFilesButton => main.NewFilesButton;
    protected Button NewFolderButton => main.NewFolderButton;
    protected Button ChooseFolderButton => main.ChooseFolderButton;
    protected Border ListSurface => main.ListSurface;
    protected Border FilePanel => main.FilePanel;
    protected DataGrid FileGrid => main.FileGrid;
    protected MenuItem NewCollectionMenuItem => main.NewCollectionMenuItem;
    protected MenuItem RestoreCollectionsMenuItem => main.RestoreCollectionsMenuItem;
    protected MenuItem NewFolderMenuItem => main.NewFolderMenuItem;
    protected MenuItem RenameMenuItem => main.RenameMenuItem;
    protected MenuItem DeleteCollectionMenuItem => main.DeleteCollectionMenuItem;
    protected MenuItem ContextOpen => main.ContextOpen;
    protected DataGridTextColumn SizeColumn => main.SizeColumn;
    protected Border DetailsPanel => main.DetailsPanel;
    protected Button OpenButton => main.OpenButton;
    protected Button UseTemplateButton => main.UseTemplateButton;
    protected Button CancelButton => main.CancelButton;
    protected Button OpenCopyButton => main.OpenCopyButton;
    protected Border NameHint => main.NameHint;
    protected TextBlock NameHintText => main.NameHintText;
    protected Button NameHintButton => main.NameHintButton;
}
