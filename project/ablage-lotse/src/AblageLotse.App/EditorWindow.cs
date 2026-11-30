using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AblageLotse.Core;

namespace AblageLotse.App;

/// <summary>Bearbeitet eine Textdatei der Ablage. Fremde Änderungen werden vor dem Speichern erkannt.</summary>
internal sealed class EditorWindow : Window
{
    private readonly ArchiveRepository repository;
    private readonly string relativePath;
    private readonly TextBlock status = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private TextDocument? document;
    private bool loading, saving, closeConfirmed;
    internal TextBox Editor { get; } = new()
    {
        AcceptsReturn = true, AcceptsTab = true, IsEnabled = false, FontFamily = new FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap,
        VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
    };
    internal bool IsDirty { get; private set; }

    public EditorWindow(ArchiveRepository repository, string relativePath, Action openExternally)
    {
        this.repository = repository; this.relativePath = relativePath;
        Style = (Style)Application.Current.FindResource(typeof(Window));
        Width = Math.Min(980, SystemParameters.WorkArea.Width); Height = Math.Min(760, SystemParameters.WorkArea.Height); MinWidth = 520; MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var root = new DockPanel { Margin = new Thickness(18) }; Content = root;
        var location = new TextBlock { Text = ArchiveBrowser.FriendlyPath(ArchiveBrowser.Parent(relativePath)), Margin = new Thickness(0, 0, 0, 10), TextTrimming = TextTrimming.CharacterEllipsis };
        location.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); DockPanel.SetDock(location, Dock.Top); root.Children.Add(location);
        var actions = new DockPanel { Margin = new Thickness(0, 12, 0, 0) }; DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(buttons, Dock.Right); actions.Children.Add(buttons);
        var wrap = new CheckBox { Content = "Zeilen umbrechen", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        wrap.SetResourceReference(Control.ForegroundProperty, "TextBrush");
        wrap.Click += (_, _) => Editor.TextWrapping = wrap.IsChecked == true ? TextWrapping.Wrap : TextWrapping.NoWrap;
        var external = new Button { Content = "Mit Windows-Programm öffnen" }; external.Click += (_, _) => openExternally();
        var save = new Button { Content = "Speichern", ToolTip = "Speichern (Strg + S)", Style = (Style)Application.Current.FindResource("PrimaryButton"), Margin = new Thickness(0) };
        save.Click += async (_, _) => await SaveAsync();
        buttons.Children.Add(wrap); buttons.Children.Add(external); buttons.Children.Add(save); actions.Children.Add(status);
        System.Windows.Automation.AutomationProperties.SetName(Editor, "Dateiinhalt");
        root.Children.Add(Editor);
        Editor.TextChanged += (_, _) => { if (!loading) SetDirty(true); };
        PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; await SaveAsync(); }
        };
        Loaded += async (_, _) =>
        {
            try { await LoadAsync(); Editor.Focus(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { status.Text = ex.Message; }
        };
        Closing += OnClosing;
        SetDirty(false);
    }

    internal async Task LoadAsync()
    {
        document = await repository.LoadTextAsync(relativePath);
        loading = true; Editor.Text = document.Text; loading = false;
        Editor.IsUndoEnabled = false; Editor.IsUndoEnabled = true;
        Editor.IsEnabled = true; SetDirty(false); status.Text = "";
    }

    internal async Task<bool> SaveAsync()
    {
        if (document == null || saving) return false;
        if (!IsDirty) return true;
        saving = true;
        var text = Editor.Text;
        try
        {
            document = await repository.SaveTextAsync(relativePath, document, text);
            SetDirty(Editor.Text != text); status.Text = "Gespeichert.";
            return !IsDirty;
        }
        catch (DocumentConflictException)
        {
            if (AppMessage.Show(this, "Die Datei wurde inzwischen an anderer Stelle geändert. Deine Fassung als Kopie daneben speichern und den neuen Stand laden?", "Datei wurde geändert", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return false;
            try
            {
                var copy = await repository.SaveTextCopyAsync(relativePath, document, text);
                await LoadAsync(); status.Text = $"Deine Fassung liegt als „{Path.GetFileName(copy)}“ daneben.";
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { status.Text = ex.Message; return false; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { status.Text = "Nicht gespeichert: " + ex.Message; return false; }
        finally { saving = false; }
    }

    private void SetDirty(bool dirty)
    {
        IsDirty = dirty;
        Title = Path.GetFileName(relativePath) + (dirty ? " · nicht gespeichert" : "");
        if (dirty && status.Text == "Gespeichert.") status.Text = "";
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (closeConfirmed || !IsDirty) return;
        e.Cancel = true;
        var answer = AppMessage.Show(this, $"Änderungen an „{Path.GetFileName(relativePath)}“ speichern?", "Bearbeiten", MessageBoxButton.YesNoCancel);
        if (answer == MessageBoxResult.Cancel || answer == MessageBoxResult.Yes && !await SaveAsync()) return;
        closeConfirmed = true;
        _ = Dispatcher.BeginInvoke(Close);
    }
}
