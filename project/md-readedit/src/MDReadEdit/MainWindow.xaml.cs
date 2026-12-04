using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Win32;

namespace MDReadEdit;

public partial class MainWindow : Window
{
    private MarkdownEditorCommands markdownCommands = null!;
    private readonly string SettingsPath;
    private readonly string SettingsDirectory;
    private readonly string WebView2DataDirectory;
    private static readonly ReaderPalette DarkPalette = new("dark", "#0b1728", "#13243b", "#f5ead8", "#aeb8c5", "#e5a044", "#a9c7ee", "#35475e", "#1c2d43", "#f5ead8", "#f5ead8", "#efbd83", "#e7ae62", "#b7cdeb", "#d9b6dd");
    private static readonly ReaderPalette LightPalette = new("light", "#fff9ef", "#fffcf7", "#18263a", "#6d7581", "#b87320", "#214e7a", "#dfd3bf", "#f1e8d9", "#26344a", "#26344a", "#8053a3", "#874d0c", "#214e7a", "#8053a3");

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;

    private string? currentFilePath;
    private bool isDirty;
    private bool isInitializing;
    private bool webViewReady;
    private readonly Dictionary<string, int> pendingReaderPages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Uri> readerFileLinks = new(StringComparer.Ordinal);
    private const string ReaderLinkHost = "mdreadedit.invalid";
    private bool isEditorVisible;
    private bool isDarkTheme;
    private bool isChangingDocuments;
    private Point tabDragStart;
    private OpenDocumentTabModel? tabDragDocument;
    private readonly List<OpenDocumentTabModel> openDocuments = new();
    private OpenDocumentTabModel? activeDocument;

    private sealed class OpenDocumentTabModel
    {
        public string? FilePath { get; set; }
        public string Text { get; set; } = string.Empty;
        public bool IsDirty { get; set; }
        public bool IsWelcome { get; set; }
        public Encoding Encoding { get; set; } = new UTF8Encoding(false, true);
        public string? Digest { get; set; }
        public TabItem? Tab { get; set; }
        public TextBlock? HeaderTitle { get; set; }
        public System.Windows.Shapes.Path? StatusIcon { get; set; }
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref uint value, uint valueSize);

    /// <summary>Technische Kennung im Kennungsraum de.solvex.&lt;name&gt;; benennt den Einstellungsordner.</summary>
    internal const string Identity = "de.solvex.mdreadedit";

    // Einstellungen und WebView2-Profil unter %LOCALAPPDATA%\de.solvex.mdreadedit; der bisherige Ordner „MD ReadEdit“ wird übernommen.
    private static string DefaultSettingsDirectory()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return LegacyDataMigration.Migrate(Path.Combine(local, "MD ReadEdit"), Path.Combine(local, Identity));
    }

    public MainWindow()
    {
        SettingsDirectory = DefaultSettingsDirectory();
        SettingsPath = Path.Combine(SettingsDirectory, "settings.json");
        WebView2DataDirectory = Path.Combine(SettingsDirectory, "WebView2");
        InitializeComponent();
        markdownCommands = new MarkdownEditorCommands(MarkdownEditor, this, () => isDarkTheme);
        Closed += (_, _) => ReaderView.Dispose();
        isDarkTheme = LoadThemePreference();
        ApplyTheme();
        isInitializing = true;
        MarkdownEditor.Text = "# Willkommen bei MD ReadEdit\n\nSchreibe Markdown im Editor und lies es anschließend als sauber formatierte Seite – ähnlich wie eine README auf GitHub.\n\n## Schnellstart\n\n| Aktion | Tastenkürzel |\n| --- | --- |\n| Lesen und Bearbeiten wechseln | **Strg+E** |\n| Datei öffnen | **Strg+O** |\n| Speichern | **Strg+S** |\n| Suche und Ersetzen | **Strg+F** |\n\n## Aufgabenliste\n\n- [x] Datei öffnen und lesen\n- [x] Änderungen bearbeiten und speichern\n- [ ] Eigene Markdown-Datei ausprobieren\n\n> Tipp: Drücke **Strg+E**, um zwischen Quelltext und Reader zu wechseln.\n\n## Markdown-Beispiel\n\n### Eine Überschrift\n\nEin Absatz mit **fetter Schrift** und einem [Link](https://github.com).\n\n> Der Reader formatiert Überschriften, Hervorhebungen und Links automatisch.\n\nÖffne eine vorhandene Datei oder bearbeite dieses Beispiel direkt.";
        isInitializing = false;
        activeDocument = new OpenDocumentTabModel { Text = MarkdownEditor.Text, IsWelcome = true };
        openDocuments.Add(activeDocument);
        var initialTab = CreateDocumentTab(activeDocument);
        DocumentTabs.Items.Add(initialTab);
        DocumentTabs.SelectedItem = initialTab;
        UpdateFileLabels();
        UpdateMode();
    }

    private TabItem CreateDocumentTab(OpenDocumentTabModel document)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        document.StatusIcon = new System.Windows.Shapes.Path
        {
            Data = System.Windows.Media.Geometry.Parse("M1,1 H11 L15,5 V15 H1 Z M4,2 V6 H10 V2 Z M4,9 H12 V14 H4 Z"),
            Width = 14,
            Height = 14,
            Stretch = System.Windows.Media.Stretch.Uniform,
            Margin = new Thickness(2, 0, 7, 0)
        };
        document.HeaderTitle = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        var closeButton = new Button
        {
            Content = "×",
            Tag = document,
            Padding = new Thickness(3, 0, 3, 0),
            MinWidth = 18,
            Margin = new Thickness(5, 0, 0, 0),
            Background = System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(0),
            ToolTip = "Tab schließen"
        };
        closeButton.Click += CloseDocumentTab_Click;
        header.Children.Add(document.StatusIcon);
        header.Children.Add(document.HeaderTitle);
        header.Children.Add(closeButton);
        document.Tab = new TabItem { Header = header, Tag = document };
        document.Tab.AllowDrop = true;
        document.Tab.ToolTip = "Tab per Ziehen verschieben";
        document.Tab.PreviewMouseLeftButtonDown += DocumentTab_PreviewMouseLeftButtonDown;
        document.Tab.PreviewMouseLeftButtonUp += DocumentTab_PreviewMouseLeftButtonUp;
        document.Tab.PreviewMouseMove += DocumentTab_PreviewMouseMove;
        document.Tab.DragOver += DocumentTab_DragOver;
        document.Tab.Drop += DocumentTab_Drop;
        UpdateDocumentTab(document);
        return document.Tab;
    }

    private void UpdateDocumentTab(OpenDocumentTabModel document)
    {
        if (document.HeaderTitle is null || document.StatusIcon is null)
            return;

        var name = string.IsNullOrWhiteSpace(document.FilePath)
            ? document.IsWelcome ? "Start" : "Unbenannt"
            : Path.GetFileName(document.FilePath);
        document.HeaderTitle.Text = name + (document.IsDirty ? " *" : string.Empty);
        var isSavedFile = !string.IsNullOrWhiteSpace(document.FilePath) && !document.IsDirty;
        document.StatusIcon.Fill = new System.Windows.Media.SolidColorBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(isSavedFile ? "#4493f8" : "#e5534b"));
    }

    private void SaveActiveDocumentState()
    {
        if (activeDocument is null)
            return;

        activeDocument.FilePath = currentFilePath;
        activeDocument.Text = MarkdownEditor.Text;
        activeDocument.IsDirty = isDirty;
        UpdateDocumentTab(activeDocument);
    }

    private void ActivateDocument(OpenDocumentTabModel document)
    {
        if (ReferenceEquals(activeDocument, document))
            return;

        SaveActiveDocumentState();
        activeDocument = document;
        currentFilePath = document.FilePath;
        isDirty = document.IsDirty;
        isInitializing = true;
        MarkdownEditor.Text = document.Text;
        isInitializing = false;
        UpdateFileLabels();
        UpdateMode();
        UpdateStatus();
        if (!isEditorVisible)
            RenderMarkdown();
    }

    private void SelectDocument(OpenDocumentTabModel document)
    {
        if (ReferenceEquals(activeDocument, document))
            return;

        isChangingDocuments = true;
        DocumentTabs.SelectedItem = document.Tab;
        isChangingDocuments = false;
        ActivateDocument(document);
    }

    private void AddDocument(OpenDocumentTabModel document, bool select)
    {
        SaveActiveDocumentState();
        openDocuments.Add(document);
        var tab = CreateDocumentTab(document);
        isChangingDocuments = true;
        DocumentTabs.Items.Add(tab);
        if (select)
            DocumentTabs.SelectedItem = tab;
        isChangingDocuments = false;
        if (select)
            ActivateDocument(document);
    }

    private void DocumentTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (isChangingDocuments)
            return;
        if (DocumentTabs.SelectedItem is TabItem { Tag: OpenDocumentTabModel document })
            ActivateDocument(document);
    }

    private void DocumentTab_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not TabItem { Tag: OpenDocumentTabModel document })
            return;

        tabDragDocument = document;
        tabDragStart = e.GetPosition(DocumentTabs);
    }

    private void DocumentTab_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => tabDragDocument = null;

    private void DocumentTab_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || tabDragDocument?.Tab is not TabItem sourceTab)
            return;

        var position = e.GetPosition(DocumentTabs);
        if (Math.Abs(position.X - tabDragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(position.Y - tabDragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        var document = tabDragDocument;
        tabDragDocument = null;
        var data = new DataObject("MDReadEdit.DocumentTab", document);
        DragDrop.DoDragDrop(sourceTab, data, DragDropEffects.Move);
    }

    private void DocumentTab_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = sender is TabItem { Tag: OpenDocumentTabModel target } &&
                    e.Data.GetData("MDReadEdit.DocumentTab") is OpenDocumentTabModel source &&
                    !ReferenceEquals(source, target)
            ? DragDropEffects.Move
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void DocumentTab_Drop(object sender, DragEventArgs e)
    {
        if (sender is not TabItem targetTab || targetTab.Tag is not OpenDocumentTabModel target ||
            e.Data.GetData("MDReadEdit.DocumentTab") is not OpenDocumentTabModel source ||
            ReferenceEquals(source, target) || source.Tab is not TabItem sourceTab)
            return;

        var sourceIndex = DocumentTabs.Items.IndexOf(sourceTab);
        var targetIndex = DocumentTabs.Items.IndexOf(targetTab);
        if (sourceIndex < 0 || targetIndex < 0)
            return;

        var insertAfterTarget = e.GetPosition(targetTab).X >= targetTab.ActualWidth / 2;
        var insertionIndex = targetIndex + (insertAfterTarget ? 1 : 0);
        if (sourceIndex < insertionIndex)
            insertionIndex--;

        var selectedTab = DocumentTabs.SelectedItem;
        isChangingDocuments = true;
        try
        {
            DocumentTabs.Items.RemoveAt(sourceIndex);
            DocumentTabs.Items.Insert(insertionIndex, sourceTab);

            var documentIndex = openDocuments.IndexOf(source);
            if (documentIndex >= 0)
            {
                openDocuments.RemoveAt(documentIndex);
                openDocuments.Insert(insertionIndex, source);
            }

            DocumentTabs.SelectedItem = selectedTab;
        }
        finally
        {
            isChangingDocuments = false;
        }

        e.Handled = true;
    }

    private void CloseDocumentTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: OpenDocumentTabModel document })
            return;

        if (document.IsDirty)
        {
            SelectDocument(document);
            var name = string.IsNullOrWhiteSpace(document.FilePath) ? "Unbenannt" : Path.GetFileName(document.FilePath);
            var result = MessageBox.Show(this, $"Möchtest du die Änderungen in „{name}“ speichern?", "Tab schließen", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
            if (result == MessageBoxResult.Cancel || (result == MessageBoxResult.Yes && !SaveDocument()))
                return;
        }

        var wasActive = ReferenceEquals(activeDocument, document);
        if (wasActive)
        {
            SaveActiveDocumentState();
            activeDocument = null;
        }

        isChangingDocuments = true;
        openDocuments.Remove(document);
        DocumentTabs.Items.Remove(document.Tab);
        isChangingDocuments = false;

        if (openDocuments.Count == 0)
        {
            var blankDocument = new OpenDocumentTabModel();
            AddDocument(blankDocument, select: true);
            SetMode(true);
            return;
        }

        if (wasActive && DocumentTabs.SelectedItem is TabItem { Tag: OpenDocumentTabModel selectedDocument })
            ActivateDocument(selectedDocument);
    }

    private bool ConfirmCloseDocuments()
    {
        foreach (var document in openDocuments.Where(item => item.IsDirty).ToArray())
        {
            SelectDocument(document);
            var name = string.IsNullOrWhiteSpace(document.FilePath) ? "Unbenannt" : Path.GetFileName(document.FilePath);
            var result = MessageBox.Show(this, $"Möchtest du die Änderungen in „{name}“ speichern?", "Ungespeicherte Änderungen", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
            if (result == MessageBoxResult.Cancel || (result == MessageBoxResult.Yes && !SaveDocument()))
                return false;
        }

        return true;
    }

    private bool LoadThemePreference()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                using var settings = JsonDocument.Parse(File.ReadAllText(SettingsPath));
                if (settings.RootElement.TryGetProperty("theme", out var theme) && theme.ValueKind == JsonValueKind.String)
                {
                    if (string.Equals(theme.GetString(), "dark", StringComparison.OrdinalIgnoreCase))
                        return true;
                    if (string.Equals(theme.GetString(), "light", StringComparison.OrdinalIgnoreCase))
                        return false;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        try
        {
            using var personalize = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return personalize?.GetValue("AppsUseLightTheme") is int useLightTheme && useLightTheme == 0;
        }
        catch
        {
            return false;
        }
    }

    private void ApplyTheme()
    {
        var palette = isDarkTheme ? DarkPalette : LightPalette;
        SetBrush("WindowBackgroundBrush", isDarkTheme ? "#0b1728" : "#f5eddf");
        SetBrush("ReaderBackgroundBrush", palette.Page);
        SetBrush("SurfaceBrush", palette.Surface);
        SetBrush("ToolbarBrush", isDarkTheme ? "#112139" : "#f0e5d3");
        SetBrush("EditorBackgroundBrush", isDarkTheme ? "#0b1728" : "#fff9ef");
        SetBrush("TextBrush", palette.Text);
        SetBrush("MutedTextBrush", palette.Muted);
        SetBrush("BorderBrush", palette.Border);
        SetBrush("LineNumberBrush", isDarkTheme ? "#91a2b9" : "#788394");
        SetBrush("ButtonBackgroundBrush", palette.Surface);
        SetBrush("ButtonBorderBrush", palette.Border);
        SetBrush("ButtonHoverBrush", isDarkTheme ? "#203753" : "#f3e7d4");
        SetBrush("ButtonHoverBorderBrush", isDarkTheme ? "#d99a45" : "#c48b42");
        MarkdownEditor.TextArea.Background = (System.Windows.Media.Brush)FindResource("EditorBackgroundBrush");
        MarkdownEditor.TextArea.Foreground = (System.Windows.Media.Brush)FindResource("TextBrush");
        ApplyEditorFormat();
        ThemeButton.Content = isDarkTheme ? "Hell" : "Dunkel";
        ThemeButton.ToolTip = $"Zu {(isDarkTheme ? "hell" : "dunkel")} wechseln · Strg+T";
        if (IsLoaded)
            ApplyWindowChromeTheme();
        if (webViewReady)
            RenderMarkdown();
    }

    private void Window_SourceInitialized(object? sender, EventArgs e) => ApplyWindowChromeTheme();

    private void ApplyWindowChromeTheme()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
            return;

        var darkMode = isDarkTheme ? 1u : 0u;
        try
        {
            if (DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref darkMode, sizeof(uint)) != 0)
                DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkModeBefore20H1, ref darkMode, sizeof(uint));

            SetCaptionColor(handle, DwmwaCaptionColor, isDarkTheme ? "#0b1728" : "#f5eddf");
            SetCaptionColor(handle, DwmwaTextColor, isDarkTheme ? "#f5ead8" : "#18263a");
            SetCaptionColor(handle, DwmwaBorderColor, isDarkTheme ? "#35475e" : "#dfd3bf");
        }
        catch (DllNotFoundException)
        {
        }
        catch (EntryPointNotFoundException)
        {
        }
    }

    private static void SetCaptionColor(IntPtr handle, int attribute, string hexColor)
    {
        var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hexColor);
        var colorRef = (uint)(color.R | color.G << 8 | color.B << 16);
        DwmSetWindowAttribute(handle, attribute, ref colorRef, sizeof(uint));
    }

    internal static void ApplyWindowChromeTheme(Window window, bool darkTheme)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
            return;

        var darkMode = darkTheme ? 1u : 0u;
        try
        {
            if (DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref darkMode, sizeof(uint)) != 0)
                DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkModeBefore20H1, ref darkMode, sizeof(uint));

            SetCaptionColor(handle, DwmwaCaptionColor, darkTheme ? "#0b1728" : "#f5eddf");
            SetCaptionColor(handle, DwmwaTextColor, darkTheme ? "#f5ead8" : "#18263a");
            SetCaptionColor(handle, DwmwaBorderColor, darkTheme ? "#35475e" : "#dfd3bf");
        }
        catch (DllNotFoundException)
        {
        }
        catch (EntryPointNotFoundException)
        {
        }
    }

    private static void SetBrush(string key, string color)
    {
        Application.Current.Resources[key] = new System.Windows.Media.SolidColorBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(color));
    }

    private void ToggleTheme()
    {
        isDarkTheme = !isDarkTheme;
        ApplyTheme();
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            var theme = isDarkTheme ? "dark" : "light";
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new { theme }, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"Design geändert, aber nicht gespeichert: {ex.Message}";
        }
    }

    private void ThemeButton_Click(object sender, RoutedEventArgs e) => ToggleTheme();

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(WebView2DataDirectory);
            ReaderView.CreationProperties = new Microsoft.Web.WebView2.Wpf.CoreWebView2CreationProperties
            {
                UserDataFolder = WebView2DataDirectory
            };
            await ReaderView.EnsureCoreWebView2Async();
            ReaderView.CoreWebView2.Settings.IsStatusBarEnabled = false;
            ReaderView.CoreWebView2.Settings.IsScriptEnabled = false;
            ReaderView.CoreWebView2.Settings.IsWebMessageEnabled = false;
            ReaderView.CoreWebView2.Settings.AreDefaultScriptDialogsEnabled = false;
            ReaderView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            ReaderView.CoreWebView2.NavigationStarting += ReaderView_NavigationStarting;
            ReaderView.CoreWebView2.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                if (Uri.TryCreate(args.Uri, UriKind.Absolute, out var uri)) OpenReaderLink(uri, args.IsUserInitiated);
            };
            ReaderView.CoreWebView2.PermissionRequested += (_, args) => args.State = Microsoft.Web.WebView2.Core.CoreWebView2PermissionState.Deny;
            ReaderView.CoreWebView2.DownloadStarting += (_, args) => args.Cancel = true;
            webViewReady = true;
            RenderMarkdown();
            StatusText.Text = "Bereit";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Reader konnte nicht gestartet werden";
            MessageBox.Show(this,
                "Die Leseansicht benötigt die Microsoft Edge WebView2 Runtime. Installiere die aktuelle Runtime und starte MD ReadEdit erneut.\n\n" + ex.Message,
                "Reader nicht verfügbar", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ReaderView_NavigationStarting(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2NavigationStartingEventArgs e)
    {
        if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri)) { e.Cancel = true; return; }
        var pageKey = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(e.Uri)));
        if (!e.IsUserInitiated && pendingReaderPages.TryGetValue(pageKey, out var count))
        {
            if (count == 1) pendingReaderPages.Remove(pageKey); else pendingReaderPages[pageKey] = count - 1;
            return;
        }
        // Nur eigene erzeugte Seiten und interne Anker dürfen im Reader navigieren.
        if (uri.AbsoluteUri == "about:blank" || uri.AbsoluteUri.StartsWith("about:blank#", StringComparison.Ordinal)) return;
        e.Cancel = true;
        var userInitiated = e.IsUserInitiated;
        Dispatcher.BeginInvoke(() => OpenReaderLink(uri, userInitiated));
    }

    private void OpenReaderLink(Uri uri, bool userInitiated)
    {
        try
        {
            // Lokale Ziele werden erst von der App geöffnet; WebView2 blockiert file:-Links aus NavigateToString-Seiten.
            if (uri.Host == ReaderLinkHost)
            {
                if (!readerFileLinks.TryGetValue(uri.AbsoluteUri, out var fileUri))
                {
                    StatusText.Text = "Dieser Dateiverweis ist nicht mehr gültig. Lade das Dokument erneut.";
                    return;
                }
                uri = fileUri;
            }
            switch (DocumentLinks.Classify(uri, userInitiated))
            {
                case LinkAction.Document: LoadDocument(uri.LocalPath); break;
                case LinkAction.Browser: Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); break;
                case LinkAction.PassiveFile: Process.Start(new ProcessStartInfo(uri.LocalPath) { UseShellExecute = true }); break;
                default: StatusText.Text = "Dieser Linktyp wird aus Sicherheitsgründen nicht geöffnet"; break;
            }
        }
        catch (Exception ex) { StatusText.Text = $"Link konnte nicht geöffnet werden: {ex.Message}"; }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!IsJsonDocument && e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && MarkdownEditor.IsKeyboardFocusWithin && ContinueMarkdownBlock())
        {
            e.Handled = true;
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
            return;

        if (IsJsonDocument && (e.Key is Key.B or Key.I or Key.K || (Keyboard.Modifiers & ModifierKeys.Shift) != 0 && e.Key is Key.X or Key.C))
            return;

        switch (e.Key)
        {
            case Key.E:
                ToggleMode();
                e.Handled = true;
                break;
            case Key.O:
                OpenDocument();
                e.Handled = true;
                break;
            case Key.S when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                SaveDocumentAs();
                e.Handled = true;
                break;
            case Key.S:
                SaveDocument();
                e.Handled = true;
                break;
            case Key.N:
                CreateNewDocument();
                e.Handled = true;
                break;
            case Key.R:
                ReloadDocument();
                e.Handled = true;
                break;
            case Key.F:
                ShowSearch();
                e.Handled = true;
                break;
            case Key.B:
                markdownCommands.WrapSelection("**", "**", "fetter Text");
                e.Handled = true;
                break;
            case Key.I:
                markdownCommands.WrapSelection("*", "*", "kursiver Text");
                e.Handled = true;
                break;
            case Key.K:
                markdownCommands.InsertLink();
                e.Handled = true;
                break;
            case Key.T:
                ToggleTheme();
                e.Handled = true;
                break;
            case Key.X when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                markdownCommands.WrapSelection("~~", "~~", "durchgestrichener Text");
                e.Handled = true;
                break;
            case Key.C when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                markdownCommands.InsertCodeBlock();
                e.Handled = true;
                break;
            case Key.D1:
                SetMode(false);
                e.Handled = true;
                break;
            case Key.D2:
                SetMode(true);
                e.Handled = true;
                break;
        }
    }

    private bool ContinueMarkdownBlock() => markdownCommands.ContinueBlock();

    private void MarkdownEditor_TextChanged(object? sender, EventArgs e)
    {
        if (isInitializing)
            return;

        isDirty = true;
        if (activeDocument is not null)
        {
            activeDocument.Text = MarkdownEditor.Text;
            activeDocument.IsDirty = true;
        }
        UpdateFileLabels();
        var lineCount = MarkdownEditor.LineCount;
        StatusText.Text = $"{MarkdownEditor.Text.Length:N0} Zeichen · {lineCount:N0} Zeilen · Nicht gespeichert";
    }

    private void ReaderButton_Click(object sender, RoutedEventArgs e) => SetMode(false);
    private void EditorButton_Click(object sender, RoutedEventArgs e) => SetMode(true);
    private void SaveButton_Click(object sender, RoutedEventArgs e) => SaveDocument();
    private void OpenButton_Click(object sender, RoutedEventArgs e) => OpenDocument();
    private void NewButton_Click(object sender, RoutedEventArgs e) => CreateNewDocument();
    private void ReloadButton_Click(object sender, RoutedEventArgs e) => ReloadDocument();
    private void SearchButton_Click(object sender, RoutedEventArgs e) => ShowSearch();

    private void FormatButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string format }) markdownCommands.Apply(format);
    }

    private void UndoButton_Click(object sender, RoutedEventArgs e)
    {
        if (MarkdownEditor.CanUndo)
            MarkdownEditor.Undo();
        MarkdownEditor.Focus();
    }

    private void ToggleMode() => SetMode(!isEditorVisible);

    private void SetMode(bool showEditor)
    {
        isEditorVisible = showEditor;
        EditorPanel.Visibility = showEditor ? Visibility.Visible : Visibility.Collapsed;
        ReaderPanel.Visibility = showEditor ? Visibility.Collapsed : Visibility.Visible;
        if (showEditor)
            MarkdownEditor.Focus();
        else
            RenderMarkdown();

        UpdateMode();
    }

    private void UpdateMode()
    {
        ApplyEditorFormat();
        var mode = isEditorVisible ? "Bearbeiten" : IsJsonDocument ? "JSON-Ansicht" : "Lesen";
        ModeText.Text = $"{mode} · Strg+E wechselt";
        ReaderButton.IsEnabled = isEditorVisible;
        EditorButton.IsEnabled = !isEditorVisible;
    }

    private void FormatJsonButton_Click(object sender, RoutedEventArgs e)
    {
        if (!IsJsonDocument) return;
        if (!JsonEditorFormatter.TryFormat(MarkdownEditor.Text, out var formatted, out var error))
        {
            UpdateStatus(error);
            return;
        }
        if (!string.Equals(formatted, MarkdownEditor.Text, StringComparison.Ordinal))
            MarkdownEditor.Document.Replace(0, MarkdownEditor.Document.TextLength, formatted);
        UpdateStatus("JSON formatiert · Strg+Z macht die Änderung rückgängig");
        MarkdownEditor.Focus();
    }

    private void ApplyEditorFormat()
    {
        var json = IsJsonDocument;
        MarkdownToolbar.Visibility = json ? Visibility.Collapsed : Visibility.Visible;
        JsonToolbar.Visibility = json ? Visibility.Visible : Visibility.Collapsed;
        MarkdownEditor.SyntaxHighlighting = json ? JsonEditorHighlighting.Create(isDarkTheme) : null;
    }

    private void RenderMarkdown()
    {
        if (!webViewReady)
            return;

        var body = IsJsonDocument ? RenderJsonDocument() : RenderMarkdownDocument();
        var html = BuildReaderHtml(body);
        var pageUri = "data:text/html;charset=utf-8;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(html));
        var pageKey = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(pageUri)));
        pendingReaderPages[pageKey] = pendingReaderPages.GetValueOrDefault(pageKey) + 1;
        ReaderView.NavigateToString(html);
    }

    private bool IsJsonDocument => string.Equals(Path.GetExtension(currentFilePath), ".json", StringComparison.OrdinalIgnoreCase);

    private string RenderMarkdownDocument() => new MarkdownDocumentRenderer(currentFilePath, readerFileLinks, ReaderLinkHost).Render(MarkdownEditor.Text);

    private string RenderJsonDocument()
    {
        readerFileLinks.Clear();
        var formatter = new MarkdownDocumentRenderer(currentFilePath, readerFileLinks, ReaderLinkHost);
        return JsonDocumentRenderer.Render(MarkdownEditor.Text, currentFilePath, formatter.RenderJsonText);
    }

    private string BuildReaderHtml(string body) => ReaderPageRenderer.Build(body, isDarkTheme ? DarkPalette : LightPalette);

    private void OpenDocument()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Datei öffnen",
            Filter = "Markdown-Dateien (*.md;*.markdown;*.mdown;*.mkd)|*.md;*.markdown;*.mdown;*.mkd|JSON-Dateien (*.json)|*.json|Textdateien (*.txt)|*.txt|Alle Dateien (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) != true)
            return;

        LoadDocument(dialog.FileName);
    }

    public void OpenFile(string path)
    {
        if (!string.IsNullOrWhiteSpace(path))
            LoadDocument(path);
    }

    private void LoadDocument(string path)
    {
        try
        {
            var fullPath = Path.GetFullPath(path);
            var existing = openDocuments.FirstOrDefault(document =>
                !string.IsNullOrWhiteSpace(document.FilePath) &&
                string.Equals(Path.GetFullPath(document.FilePath), fullPath, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                SelectDocument(existing);
                SetMode(false);
                return;
            }

            var file = TextFile.Read(fullPath);
            var document = new OpenDocumentTabModel { FilePath = fullPath, Text = file.Text, Encoding = file.Encoding, Digest = file.Digest };
            if (openDocuments.Count == 1 && openDocuments[0].IsWelcome && !openDocuments[0].IsDirty)
            {
                openDocuments.Clear();
                DocumentTabs.Items.Clear();
                activeDocument = null;
            }
            AddDocument(document, select: true);
            SetMode(false);
            UpdateStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Die Datei konnte nicht geöffnet werden.\n\n{ex.Message}", "Öffnen fehlgeschlagen", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0)
            return;

        LoadDocument(files[0]);
    }

    private bool SaveDocument()
    {
        if (string.IsNullOrWhiteSpace(currentFilePath))
            return SaveDocumentAs();

        try
        {
            var digest = TextFile.Save(currentFilePath, MarkdownEditor.Text, activeDocument?.Encoding ?? new UTF8Encoding(false, true), activeDocument?.Digest);
            if (activeDocument is not null) activeDocument.Digest = digest;
            isDirty = false;
            SaveActiveDocumentState();
            UpdateFileLabels();
            UpdateStatus("Gespeichert");
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Die Datei konnte nicht gespeichert werden.\n\n{ex.Message}", "Speichern fehlgeschlagen", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private bool SaveDocumentAs()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Datei speichern",
            Filter = "Markdown-Datei (*.md)|*.md|JSON-Datei (*.json)|*.json|Alle Dateien (*.*)|*.*",
            FilterIndex = string.Equals(Path.GetExtension(currentFilePath), ".json", StringComparison.OrdinalIgnoreCase) ? 2 : 1,
            DefaultExt = string.Equals(Path.GetExtension(currentFilePath), ".json", StringComparison.OrdinalIgnoreCase) ? ".json" : ".md",
            AddExtension = true,
            FileName = string.IsNullOrWhiteSpace(currentFilePath) ? "Dokument.md" : Path.GetFileName(currentFilePath)
        };

        if (dialog.ShowDialog(this) != true)
            return false;

        var previousPath = currentFilePath;
        var previousDigest = activeDocument?.Digest;
        if (activeDocument is not null && !string.Equals(previousPath, dialog.FileName, StringComparison.OrdinalIgnoreCase)) activeDocument.Digest = null;
        currentFilePath = dialog.FileName;
        if (activeDocument is not null)
            activeDocument.FilePath = currentFilePath;
        if (!SaveDocument())
        {
            currentFilePath = previousPath;
            if (activeDocument is not null)
                { activeDocument.FilePath = previousPath; activeDocument.Digest = previousDigest; }
            UpdateFileLabels();
            return false;
        }

        UpdateMode();
        if (!isEditorVisible) RenderMarkdown();
        return true;
    }

    private void CreateNewDocument()
    {
        AddDocument(new OpenDocumentTabModel(), select: true);
        UpdateStatus("Neues Dokument");
        SetMode(true);
    }

    private void ReloadDocument()
    {
        if (string.IsNullOrWhiteSpace(currentFilePath))
        {
            StatusText.Text = "Dieses Dokument hat noch keinen Dateipfad";
            return;
        }

        if (isDirty)
        {
            var result = MessageBox.Show(this,
                $"„{Path.GetFileName(currentFilePath)}“ vom Datenträger neu laden? Ungespeicherte Änderungen in diesem Tab gehen dabei verloren.",
                "Datei neu laden", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result != MessageBoxResult.Yes)
                return;
        }

        try
        {
            var file = TextFile.Read(currentFilePath);
            var content = file.Text;
            isInitializing = true;
            MarkdownEditor.Text = content;
            isInitializing = false;
            isDirty = false;
            if (activeDocument is not null)
            {
                activeDocument.Text = content;
                activeDocument.Encoding = file.Encoding;
                activeDocument.Digest = file.Digest;
                activeDocument.IsDirty = false;
            }
            UpdateFileLabels();
            UpdateStatus("Datei neu geladen");
            if (!isEditorVisible)
                RenderMarkdown();
        }
        catch (Exception ex)
        {
            isInitializing = false;
            MessageBox.Show(this, $"Die Datei konnte nicht neu geladen werden.\n\n{ex.Message}", "Neu laden fehlgeschlagen", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void UpdateFileLabels()
    {
        Title = "MD ReadEdit";
        if (activeDocument is not null)
        {
            activeDocument.FilePath = currentFilePath;
            activeDocument.Text = MarkdownEditor.Text;
            activeDocument.IsDirty = isDirty;
            UpdateDocumentTab(activeDocument);
        }
        ReloadButton.IsEnabled = !string.IsNullOrWhiteSpace(currentFilePath);
    }

    private void UpdateStatus(string? message = null)
    {
        StatusText.Text = message ?? $"{MarkdownEditor.Text.Length:N0} Zeichen · {MarkdownEditor.LineCount:N0} Zeilen";
    }

    private void ShowSearch()
    {
        SearchPanel.Visibility = Visibility.Visible;
        SetMode(true);
        FindTextBox.Focus();
        FindTextBox.SelectAll();
    }

    private void CloseSearchButton_Click(object sender, RoutedEventArgs e)
    {
        SearchPanel.Visibility = Visibility.Collapsed;
        MarkdownEditor.Focus();
    }

    private void FindButton_Click(object sender, RoutedEventArgs e) => FindNext();

    private void FindNext()
    {
        var query = FindTextBox.Text;
        if (string.IsNullOrEmpty(query))
            return;

        var text = MarkdownEditor.Text;
        var start = Math.Min(MarkdownEditor.SelectionStart + MarkdownEditor.SelectionLength, text.Length);
        var index = text.IndexOf(query, start, StringComparison.CurrentCultureIgnoreCase);
        if (index < 0 && start > 0)
            index = text.IndexOf(query, StringComparison.CurrentCultureIgnoreCase);

        if (index < 0)
        {
            StatusText.Text = "Kein Treffer gefunden";
            return;
        }

        MarkdownEditor.Focus();
        MarkdownEditor.Select(index, query.Length);
        MarkdownEditor.ScrollToLine(MarkdownEditor.Document.GetLineByOffset(index).LineNumber);
        StatusText.Text = "Treffer markiert";
    }

    private void ReplaceButton_Click(object sender, RoutedEventArgs e)
    {
        var query = FindTextBox.Text;
        if (string.IsNullOrEmpty(query))
            return;

        var original = MarkdownEditor.Text;
        var updated = original.Replace(query, ReplaceTextBox.Text, StringComparison.CurrentCultureIgnoreCase);
        if (updated == original)
        {
            StatusText.Text = "Kein Treffer gefunden";
            return;
        }

        MarkdownEditor.Text = updated;
        StatusText.Text = "Alle Treffer ersetzt";
        FindNext();
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!ConfirmCloseDocuments())
            e.Cancel = true;
    }
}
