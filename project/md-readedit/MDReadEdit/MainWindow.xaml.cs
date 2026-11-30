using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Ganss.Xss;
using Markdig;
using Microsoft.Win32;

namespace MDReadEdit;

public partial class MainWindow : Window
{
    private static readonly MarkdownPipeline MarkdownPipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .Build();
    private static readonly HtmlSanitizer HtmlSanitizer = CreateHtmlSanitizer();
    private static readonly Regex ImageTagPattern = new("<img\\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex AnchorTagPattern = new("<a\\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SourceAttributePattern = new("(?<prefix>\\bsrc\\s*=\\s*)(?:\"(?<value>[^\"]*)\"|'(?<value>[^']*)'|(?<value>[^\\s>]+))", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex HrefAttributePattern = new("(?<prefix>\\bhref\\s*=\\s*)(?:\"(?<value>[^\"]*)\"|'(?<value>[^']*)'|(?<value>[^\\s>]+))", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex JsonTokenPattern = new("(?<string>\"(?:\\\\.|[^\"\\\\])*\")(?<space>\\s*)(?<colon>:)?|(?<number>-?(?:0|[1-9]\\d*)(?:\\.\\d+)?(?:[eE][+-]?\\d+)?)|(?<literal>\\b(?:true|false|null)\\b)", RegexOptions.Compiled);
    private static readonly Regex MarkdownListMarkerPattern = new("^(?<indent>[ \\t]*)(?<marker>[-+*]|\\d+[.)])\\s+(?<task>\\[[ xX]\\]\\s+)?", RegexOptions.Compiled);
    private static readonly Regex MarkdownQuotePrefixPattern = new("^(?<prefix>[ \\t]*(?:>\\s*)+)", RegexOptions.Compiled);
    private readonly string SettingsPath;
    private readonly string SettingsDirectory;
    private readonly string WebView2DataDirectory;
    private readonly bool isolatedChecks;
    private readonly TaskCompletionSource readerReady = new();
    internal Task ReaderReady => readerReady.Task;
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

    private sealed record ReaderPalette(
        string ColorScheme, string Page, string Surface, string Text, string Muted, string Accent, string Link,
        string Border, string InlineCodeBackground, string InlineCodeText, string CodeText,
        string JsonString, string JsonNumber, string JsonBoolean, string JsonLiteral);

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref uint value, uint valueSize);

    public MainWindow() : this(null) { }

    internal MainWindow(string? dataDirectory)
    {
        isolatedChecks = dataDirectory is not null;
        SettingsDirectory = dataDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MD ReadEdit");
        SettingsPath = Path.Combine(SettingsDirectory, "settings.json");
        WebView2DataDirectory = Path.Combine(SettingsDirectory, "WebView2");
        InitializeComponent();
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
            readerReady.TrySetResult();
        }
        catch (Exception ex)
        {
            StatusText.Text = "Reader konnte nicht gestartet werden";
            readerReady.TrySetException(ex);
            if (isolatedChecks) return;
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
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && MarkdownEditor.IsKeyboardFocusWithin && ContinueMarkdownBlock())
        {
            e.Handled = true;
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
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
                WrapSelection("**", "**", "fetter Text");
                e.Handled = true;
                break;
            case Key.I:
                WrapSelection("*", "*", "kursiver Text");
                e.Handled = true;
                break;
            case Key.K:
                InsertLink();
                e.Handled = true;
                break;
            case Key.T:
                ToggleTheme();
                e.Handled = true;
                break;
            case Key.X when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                WrapSelection("~~", "~~", "durchgestrichener Text");
                e.Handled = true;
                break;
            case Key.C when (Keyboard.Modifiers & ModifierKeys.Shift) != 0:
                InsertCodeBlock();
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

    private bool ContinueMarkdownBlock()
    {
        if (MarkdownEditor.SelectionLength > 0)
            return false;

        var document = MarkdownEditor.Document;
        var caret = MarkdownEditor.CaretOffset;
        var line = document.GetLineByOffset(caret);
        var lineText = document.GetText(line);
        var caretInLine = caret - line.Offset;
        var textBeforeCaret = lineText[..caretInLine];
        var textAfterCaret = lineText[caretInLine..];
        var listMarker = MarkdownListMarkerPattern.Match(lineText);

        if (listMarker.Success && textBeforeCaret.StartsWith(listMarker.Value, StringComparison.Ordinal))
        {
            var itemTextBeforeCaret = textBeforeCaret[listMarker.Length..];
            if (string.IsNullOrWhiteSpace(itemTextBeforeCaret) && string.IsNullOrWhiteSpace(textAfterCaret))
            {
                document.Remove(line.Offset, listMarker.Length);
                MarkdownEditor.CaretOffset = line.Offset;
                return true;
            }

            var marker = listMarker.Groups["marker"].Value;
            var nextMarker = marker;
            if (char.IsDigit(marker[0]))
            {
                var numberText = Regex.Match(marker, "\\d+").Value;
                if (int.TryParse(numberText, out var number))
                    nextMarker = marker.Replace(numberText, (number + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
            }

            if (listMarker.Groups["task"].Success)
                nextMarker += " [ ]";

            var prefix = listMarker.Groups["indent"].Value + nextMarker + " ";
            var insertion = Environment.NewLine + prefix;
            document.Insert(caret, insertion);
            MarkdownEditor.CaretOffset = caret + insertion.Length;
            return true;
        }

        var quotePrefix = MarkdownQuotePrefixPattern.Match(lineText);
        if (quotePrefix.Success && textBeforeCaret.StartsWith(quotePrefix.Value, StringComparison.Ordinal))
        {
            var quoteTextBeforeCaret = textBeforeCaret[quotePrefix.Length..];
            if (string.IsNullOrWhiteSpace(quoteTextBeforeCaret) && string.IsNullOrWhiteSpace(textAfterCaret))
            {
                document.Remove(line.Offset, quotePrefix.Length);
                MarkdownEditor.CaretOffset = line.Offset;
                return true;
            }

            var insertion = Environment.NewLine + quotePrefix.Value;
            document.Insert(caret, insertion);
            MarkdownEditor.CaretOffset = caret + insertion.Length;
            return true;
        }

        return false;
    }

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
        if (sender is not FrameworkElement { Tag: string format })
            return;

        switch (format)
        {
            case "h1": ApplyHeading(1); break;
            case "h2": ApplyHeading(2); break;
            case "h3": ApplyHeading(3); break;
            case "bold": WrapSelection("**", "**", "fetter Text"); break;
            case "italic": WrapSelection("*", "*", "kursiver Text"); break;
            case "strike": WrapSelection("~~", "~~", "durchgestrichener Text"); break;
            case "link": InsertLink(); break;
            case "image": InsertImage(); break;
            case "quote": PrefixLines("> "); break;
            case "bullet": PrefixLines("- ", toggleWhenAllMatch: true); break;
            case "numbered": PrefixNumberedLines(); break;
            case "task": PrefixLines("- [ ] ", toggleWhenAllMatch: true); break;
            case "inlineCode": WrapSelection("`", "`", "Code"); break;
            case "code": InsertCodeBlock(); break;
            case "table": InsertTable(); break;
            case "rule": InsertHorizontalRule(); break;
        }
    }

    private void UndoButton_Click(object sender, RoutedEventArgs e)
    {
        if (MarkdownEditor.CanUndo)
            MarkdownEditor.Undo();
        MarkdownEditor.Focus();
    }

    private void WrapSelection(string prefix, string suffix, string placeholder)
    {
        var start = MarkdownEditor.SelectionStart;
        var selected = MarkdownEditor.SelectedText;
        var content = selected.Length == 0 ? placeholder : selected;
        var replacement = prefix + content + suffix;
        MarkdownEditor.Select(start, MarkdownEditor.SelectionLength);
        MarkdownEditor.SelectedText = replacement;
        var contentStart = start + prefix.Length;
        MarkdownEditor.Select(contentStart, content.Length);
        MarkdownEditor.Focus();
    }

    private void InsertLink()
    {
        var start = MarkdownEditor.SelectionStart;
        var selected = MarkdownEditor.SelectedText;
        var label = selected.Length == 0 ? "Linktext" : selected;
        var url = "https://example.com";
        var replacement = $"[{label}]({url})";
        MarkdownEditor.Select(start, MarkdownEditor.SelectionLength);
        MarkdownEditor.SelectedText = replacement;
        var urlStart = start + label.Length + 3;
        MarkdownEditor.Select(urlStart, url.Length);
        MarkdownEditor.Focus();
    }

    private void InsertImage()
    {
        var start = MarkdownEditor.SelectionStart;
        var alt = MarkdownEditor.SelectedText.Length == 0 ? "Alternativtext" : MarkdownEditor.SelectedText;
        var path = "bilder/bild.png";
        var replacement = $"![{alt}]({path})";
        MarkdownEditor.Select(start, MarkdownEditor.SelectionLength);
        MarkdownEditor.SelectedText = replacement;
        MarkdownEditor.Select(start + 2, alt.Length);
        MarkdownEditor.Focus();
    }

    private void InsertCodeBlock()
    {
        var start = MarkdownEditor.SelectionStart;
        var selected = MarkdownEditor.SelectedText;
        var newline = Environment.NewLine;
        var content = selected.Length == 0 ? string.Empty : selected;
        var replacement = $"```{newline}{content}{newline}```";
        MarkdownEditor.Select(start, MarkdownEditor.SelectionLength);
        MarkdownEditor.SelectedText = replacement;
        var contentStart = start + 3 + newline.Length;
        MarkdownEditor.Select(contentStart, content.Length);
        MarkdownEditor.Focus();
    }

    private void InsertTable()
    {
        var dialog = new TableDialog { Owner = this, IsDarkTheme = isDarkTheme };
        if (dialog.ShowDialog() != true)
            return;

        var start = MarkdownEditor.SelectionStart;
        var selectionLength = MarkdownEditor.SelectionLength;
        var text = MarkdownEditor.Text;
        var end = start + selectionLength;
        var prefix = start == 0 || text[..start].EndsWith("\n\n", StringComparison.Ordinal)
            ? string.Empty
            : text[..start].EndsWith('\n') ? "\n" : "\n\n";
        var suffix = end == text.Length || text[end..].StartsWith("\n\n", StringComparison.Ordinal)
            ? string.Empty
            : text[end..].StartsWith('\n') ? "\n" : "\n\n";
        var headers = Enumerable.Range(1, dialog.ColumnCount).Select(index => $"Spalte {index}");
        var separator = Enumerable.Repeat("---", dialog.ColumnCount);
        var data = Enumerable.Range(1, dialog.RowCount)
            .Select(_ => string.Join(" | ", Enumerable.Repeat("Inhalt", dialog.ColumnCount)));
        var table = $"| {string.Join(" | ", headers)} |\n| {string.Join(" | ", separator)} |\n" +
                    string.Join("\n", data.Select(row => $"| {row} |"));

        MarkdownEditor.Select(start, selectionLength);
        MarkdownEditor.SelectedText = prefix + table + suffix;
        var headerStart = start + prefix.Length + 2;
        MarkdownEditor.Select(headerStart, "Spalte 1".Length);
        MarkdownEditor.Focus();
    }

    private void InsertHorizontalRule()
    {
        var start = MarkdownEditor.SelectionStart;
        var selectedLength = MarkdownEditor.SelectionLength;
        var text = MarkdownEditor.Text;
        var prefix = start > 0 && text[start - 1] != '\n' ? Environment.NewLine : string.Empty;
        var suffix = start + selectedLength < text.Length && text[start + selectedLength] != '\n' ? Environment.NewLine : string.Empty;
        var insertion = $"{prefix}---{suffix}";
        MarkdownEditor.Select(start, selectedLength);
        MarkdownEditor.SelectedText = insertion;
        MarkdownEditor.Select(start + insertion.Length, 0);
        MarkdownEditor.Focus();
    }

    private void ApplyHeading(int level)
    {
        TransformSelectedLines(line =>
        {
            var indentLength = line.Length - line.TrimStart().Length;
            var indent = line[..indentLength];
            var content = line[indentLength..].TrimEnd('\r');
            content = Regex.Replace(content, "^#{1,6}\\s*", string.Empty);
            var carriageReturn = line.EndsWith('\r') ? "\r" : string.Empty;
            return $"{indent}{new string('#', level)} {content}{carriageReturn}";
        });
    }

    private void PrefixLines(string prefix, bool toggleWhenAllMatch = false)
    {
        TransformSelectedLines(line =>
        {
            var indentLength = line.Length - line.TrimStart().Length;
            var indent = line[..indentLength];
            var body = line[indentLength..];
            return $"{indent}{prefix}{body}";
        }, toggleWhenAllMatch ? prefix : null);
    }

    private void PrefixNumberedLines()
    {
        var number = 1;
        TransformSelectedLines(line =>
        {
            var indentLength = line.Length - line.TrimStart().Length;
            var indent = line[..indentLength];
            var body = line[indentLength..];
            return $"{indent}{number++}. {body}";
        });
    }

    private void TransformSelectedLines(Func<string, string> transform, string? togglePrefix = null)
    {
        var text = MarkdownEditor.Text;
        var selectionStart = MarkdownEditor.SelectionStart;
        var selectionEnd = selectionStart + MarkdownEditor.SelectionLength;
        var hadSelection = MarkdownEditor.SelectionLength > 0;
        var lineStart = selectionStart == 0 ? 0 : text.LastIndexOf('\n', selectionStart - 1) + 1;
        var endProbe = selectionEnd > lineStart ? selectionEnd - 1 : selectionEnd;
        var lineEnd = text.IndexOf('\n', Math.Min(endProbe, text.Length));
        if (lineEnd < 0)
            lineEnd = text.Length;

        var segment = text[lineStart..lineEnd];
        var lines = segment.Split('\n');
        var meaningfulLines = lines.Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
        var allMatch = togglePrefix is not null && meaningfulLines.Length > 0 && meaningfulLines.All(line =>
        {
            var body = line.TrimStart();
            return body.StartsWith(togglePrefix, StringComparison.Ordinal);
        });

        var updated = string.Join("\n", lines.Select(line =>
        {
            if (allMatch && togglePrefix is not null)
            {
                var indentLength = line.Length - line.TrimStart().Length;
                var indent = line[..indentLength];
                var body = line[indentLength..];
                return indent + body[togglePrefix.Length..];
            }

            return transform(line);
        }));

        MarkdownEditor.Select(lineStart, lineEnd - lineStart);
        MarkdownEditor.SelectedText = updated;
        if (!hadSelection)
        {
            var caret = Math.Min(lineStart + updated.Length, MarkdownEditor.Text.Length);
            MarkdownEditor.Select(caret, 0);
        }
        else
        {
            MarkdownEditor.Select(lineStart, updated.Length);
        }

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
        var mode = isEditorVisible ? "Bearbeiten" : IsJsonDocument ? "JSON-Ansicht" : "Lesen";
        ModeText.Text = $"{mode} · Strg+E wechselt";
        ReaderButton.IsEnabled = isEditorVisible;
        EditorButton.IsEnabled = !isEditorVisible;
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

    private string RenderMarkdownDocument()
    {
        var rendered = Markdown.ToHtml(MarkdownEditor.Text, MarkdownPipeline);
        readerFileLinks.Clear();
        // Erst lokale Links zu internen Verweisen umformen, damit auch explizite file:-Links erhalten bleiben.
        var safeHtml = HtmlSanitizer.Sanitize(RewriteRelativeLinks(rendered));
        return RewriteRelativeImages(safeHtml);
    }

    private string RenderJsonDocument()
    {
        try
        {
            using var document = JsonDocument.Parse(MarkdownEditor.Text);
            var source = JsonSerializer.Serialize(document.RootElement, new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            var fileName = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(currentFilePath) ? "JSON-Dokument" : Path.GetFileName(currentFilePath));
            return $$"""
                <header class="json-heading">
                  <div class="eyebrow">STRUKTURIERTE DATEN</div>
                  <h1>{{fileName}}</h1>
                  <p>Die JSON-Datei wird als übersichtliche Struktur dargestellt. Den Quelltext kannst du im Editor bearbeiten.</p>
                </header>
                <section class="json-tree">{{RenderJsonElement(document.RootElement, null, 0)}}</section>
                <details class="json-source">
                  <summary>JSON-Quelltext anzeigen</summary>
                  <pre><code>{{HighlightJson(source)}}</code></pre>
                </details>
                """;
        }
        catch (JsonException ex)
        {
            var location = ex.LineNumber is long line ? $"Zeile {line + 1}" : "unbekannte Zeile";
            return $$"""
                <header class="json-heading">
                  <div class="eyebrow">JSON-DATEI</div>
                  <h1>JSON konnte nicht gelesen werden</h1>
                  <p class="json-error">{{WebUtility.HtmlEncode($"{location}: {ex.Message}")}}</p>
                </header>
                <pre><code>{{HighlightJson(MarkdownEditor.Text)}}</code></pre>
                """;
        }
    }

    private static string RenderJsonElement(JsonElement element, string? key, int depth)
    {
        var encodedKey = WebUtility.HtmlEncode(key ?? "JSON-Inhalt");
        if (element.ValueKind == JsonValueKind.Object)
        {
            var properties = element.EnumerateObject().ToArray();
            var semanticLabel = GetJsonObjectLabel(element);
            var suffix = string.IsNullOrWhiteSpace(semanticLabel) ? string.Empty : $" <span class=\"json-summary-detail\">{WebUtility.HtmlEncode(semanticLabel)}</span>";
            var open = depth == 0 ? " open" : string.Empty;
            var content = new StringBuilder();
            foreach (var property in properties)
                content.Append(RenderJsonElement(property.Value, property.Name, depth + 1));

            return $$"""
                <details class="json-node json-object"{{open}}>
                  <summary><span class="json-summary-key">{{encodedKey}}</span><span class="json-type">Objekt · {{properties.Length}} Felder</span>{{suffix}}</summary>
                  <div class="json-children">{{content}}</div>
                </details>
                """;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            var items = element.EnumerateArray().ToArray();
            var open = depth == 0 ? " open" : string.Empty;
            var content = new StringBuilder();
            for (var index = 0; index < items.Length; index++)
            {
                content.Append("<div class=\"json-array-item\"><span class=\"json-index\">");
                content.Append(index.ToString(System.Globalization.CultureInfo.InvariantCulture));
                content.Append("</span>");
                content.Append(RenderJsonElement(items[index], null, depth + 1));
                content.Append("</div>");
            }

            return $$"""
                <details class="json-node json-array"{{open}}>
                  <summary><span class="json-summary-key">{{encodedKey}}</span><span class="json-type">Liste · {{items.Length}} Einträge</span></summary>
                  <div class="json-children">{{content}}</div>
                </details>
                """;
        }

        var (type, value, cssClass) = element.ValueKind switch
        {
            JsonValueKind.String => ("Text", element.GetString() ?? string.Empty, "json-string"),
            JsonValueKind.Number => ("Zahl", element.GetRawText(), "json-number"),
            JsonValueKind.True => ("Wahr", "true", "json-boolean"),
            JsonValueKind.False => ("Falsch", "false", "json-boolean"),
            _ => ("Null", "null", "json-null")
        };

        return $$"""
            <div class="json-field">
              <div class="json-field-head"><span class="json-field-key">{{encodedKey}}</span><span class="json-type">{{type}}</span></div>
              <div class="json-value {{cssClass}}">{{WebUtility.HtmlEncode(value)}}</div>
            </div>
            """;
    }

    private static string? GetJsonObjectLabel(JsonElement element)
    {
        foreach (var candidate in new[] { "repository", "name", "title", "id" })
        {
            if (element.TryGetProperty(candidate, out var value) && value.ValueKind == JsonValueKind.String)
                return value.GetString();
        }

        return null;
    }

    private static string HighlightJson(string source)
    {
        var result = new StringBuilder(source.Length + 128);
        var position = 0;
        foreach (Match match in JsonTokenPattern.Matches(source))
        {
            result.Append(WebUtility.HtmlEncode(source[position..match.Index]));
            if (match.Groups["string"].Success)
            {
                var cssClass = match.Groups["colon"].Success ? "json-code-key" : "json-code-string";
                result.Append("<span class=\"").Append(cssClass).Append("\">")
                    .Append(WebUtility.HtmlEncode(match.Groups["string"].Value)).Append("</span>")
                    .Append(WebUtility.HtmlEncode(match.Groups["space"].Value))
                    .Append(WebUtility.HtmlEncode(match.Groups["colon"].Value));
            }
            else
            {
                var cssClass = match.Groups["number"].Success ? "json-code-number" : "json-code-literal";
                result.Append("<span class=\"").Append(cssClass).Append("\">")
                    .Append(WebUtility.HtmlEncode(match.Value)).Append("</span>");
            }

            position = match.Index + match.Length;
        }

        result.Append(WebUtility.HtmlEncode(source[position..]));
        return result.ToString();
    }

    private string RewriteRelativeImages(string html)
    {
        if (string.IsNullOrWhiteSpace(currentFilePath))
            return html;

        var baseDirectory = Path.GetDirectoryName(Path.GetFullPath(currentFilePath));
        if (string.IsNullOrWhiteSpace(baseDirectory))
            return html;

        return ImageTagPattern.Replace(html, match => RewriteImageTag(match.Value, baseDirectory));
    }

    private static string RewriteImageTag(string tag, string baseDirectory)
    {
        var sourceMatch = SourceAttributePattern.Match(tag);
        if (!sourceMatch.Success)
            return tag;

        var source = WebUtility.HtmlDecode(sourceMatch.Groups["value"].Value).Trim();
        if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && (uri.Scheme is "http" or "https" or "data"))
            return tag;

        try
        {
            var pathPart = source.Split('?', '#')[0];
            var decodedPath = Uri.UnescapeDataString(pathPart).Replace('/', Path.DirectorySeparatorChar);
            var fullPath = Path.GetFullPath(Path.IsPathRooted(decodedPath) ? decodedPath : Path.Combine(baseDirectory, decodedPath));
            if (DocumentLinks.IsNetworkPath(fullPath)) return SourceAttributePattern.Replace(tag, "", 1);
            var file = new FileInfo(fullPath);
            if (!file.Exists || file.Length > 12 * 1024 * 1024)
                return tag;

            var mimeType = Path.GetExtension(fullPath).ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".gif" => "image/gif",
                ".webp" => "image/webp",
                ".bmp" => "image/bmp",
                ".ico" => "image/x-icon",
                ".svg" => "image/svg+xml",
                _ => null
            };
            if (mimeType is null)
                return tag;

            var dataUri = $"data:{mimeType};base64,{Convert.ToBase64String(File.ReadAllBytes(fullPath))}";
            return SourceAttributePattern.Replace(tag, attribute => attribute.Groups["prefix"].Value + "\"" + WebUtility.HtmlEncode(dataUri) + "\"", 1);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or UriFormatException or NotSupportedException)
        {
            return tag;
        }
    }

    private string RewriteRelativeLinks(string html)
    {
        if (string.IsNullOrWhiteSpace(currentFilePath))
            return html;

        var baseDirectory = Path.GetDirectoryName(Path.GetFullPath(currentFilePath));
        if (string.IsNullOrWhiteSpace(baseDirectory))
            return html;

        return AnchorTagPattern.Replace(html, match =>
        {
            var hrefMatch = HrefAttributePattern.Match(match.Value);
            if (!hrefMatch.Success)
                return match.Value;

            var href = WebUtility.HtmlDecode(hrefMatch.Groups["value"].Value).Trim();
            if (href.StartsWith('#') || (Uri.TryCreate(href, UriKind.Absolute, out var absolute) && absolute.Scheme is "http" or "https" or "mailto"))
                return match.Value;

            try
            {
                Uri fileUri;
                if (Uri.TryCreate(href, UriKind.Absolute, out absolute))
                {
                    if (!absolute.IsFile) return match.Value;
                    fileUri = absolute;
                }
                else
                {
                    var pathPart = href.Split('?', '#')[0];
                    var decodedPath = Uri.UnescapeDataString(pathPart).Replace('/', Path.DirectorySeparatorChar);
                    var fullPath = Path.GetFullPath(Path.Combine(baseDirectory, decodedPath));
                    fileUri = new Uri(fullPath);
                }
                if (DocumentLinks.IsNetworkPath(fileUri.LocalPath)) return HrefAttributePattern.Replace(match.Value, "", 1);

                var readerUri = $"https://{ReaderLinkHost}/{Guid.NewGuid():N}";
                readerFileLinks[readerUri] = fileUri;
                return HrefAttributePattern.Replace(match.Value, attribute => attribute.Groups["prefix"].Value + "\"" + readerUri + "\"", 1);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or UriFormatException or NotSupportedException)
            {
                return match.Value;
            }
        });
    }

    private static HtmlSanitizer CreateHtmlSanitizer()
    {
        var sanitizer = new HtmlSanitizer();
        sanitizer.AllowedTags.Clear();
        sanitizer.AllowedTags.UnionWith(new[]
        {
            "a", "abbr", "b", "blockquote", "br", "code", "del", "div", "em", "h1", "h2", "h3", "h4", "h5", "h6",
            "hr", "i", "img", "input", "li", "ol", "p", "pre", "s", "span", "strong", "sub", "sup", "table", "tbody",
            "td", "th", "thead", "tr", "u", "ul"
        });
        sanitizer.AllowedAttributes.Clear();
        sanitizer.AllowedAttributes.UnionWith(new[] { "align", "alt", "checked", "class", "colspan", "disabled", "height", "href", "rowspan", "src", "start", "title", "type", "width" });
        sanitizer.AllowedSchemes.Clear();
        sanitizer.AllowedSchemes.UnionWith(new[] { "http", "https", "mailto" });
        sanitizer.UriAttributes.Clear();
        sanitizer.UriAttributes.UnionWith(new[] { "href", "src" });
        sanitizer.AllowedCssProperties.Clear();
        sanitizer.AllowedAtRules.Clear();
        return sanitizer;
    }

    private string BuildReaderHtml(string body)
    {
        var palette = isDarkTheme ? DarkPalette : LightPalette;
        var html = $$"""
            <!doctype html>
            <html lang="de">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src data: https: http:; style-src 'unsafe-inline'; font-src 'none'; base-uri 'none'; form-action 'none'">
              <style>
                :root {
                  color-scheme: {{palette.ColorScheme}};
                  --page: {{palette.Page}}; --surface: {{palette.Surface}}; --ink: {{palette.Text}};
                  --muted: {{palette.Muted}}; --accent: {{palette.Accent}}; --link: {{palette.Link}};
                  --line: {{palette.Border}}; --inline-code: {{palette.InlineCodeBackground}};
                  --inline-code-text: {{palette.InlineCodeText}}; --code-text: {{palette.CodeText}};
                  --json-string: {{palette.JsonString}}; --json-number: {{palette.JsonNumber}};
                  --json-boolean: {{palette.JsonBoolean}}; --json-literal: {{palette.JsonLiteral}};
                }
                * { box-sizing: border-box; }
                body { margin: 0; background: var(--page); color: var(--ink); font: 16px/1.6 -apple-system, BlinkMacSystemFont, "Segoe UI", sans-serif; }
                main { max-width: 1012px; margin: 16px auto; padding: 32px 40px 48px; border: 1px solid var(--line); border-radius: 6px; background: var(--page); overflow-wrap: anywhere; }
                h1, h2, h3, h4 { color: var(--ink); line-height: 1.25; letter-spacing: -.02em; margin: 1.5em 0 .6em; }
                h1 { font-size: 2em; margin-top: .15em; padding-bottom: .38em; border-bottom: 1px solid var(--line); }
                h2 { font-size: 1.5em; padding-bottom: .3em; border-bottom: 1px solid var(--line); }
                h3 { font-size: 1.25em; }
                p { margin: 0 0 16px; }
                p[align="center"], h1[align="center"], div[align="center"] { text-align: center; }
                a { color: var(--link); text-decoration-thickness: 1px; text-underline-offset: 3px; }
                blockquote { margin: 1.4em 0; padding: .25em 1.2em; border-left: 3px solid var(--line); color: var(--muted); }
                ul, ol { padding-left: 1.5em; }
                li { padding-left: .25em; margin: .25em 0; }
                ul.contains-task-list { padding-left: .1em; }
                li.task-list-item { list-style: none; margin-left: 0; }
                li.task-list-item input[type="checkbox"] { margin: 0 .55em 0 0; accent-color: var(--link); vertical-align: -1px; }
                code { padding: .12em .38em; border-radius: 6px; background: var(--inline-code); color: var(--inline-code-text); font: .9em "Cascadia Code", Consolas, monospace; }
                pre { overflow: auto; padding: 16px; border: 1px solid var(--line); border-radius: 6px; background: var(--surface); color: var(--code-text); line-height: 1.5; }
                pre code { padding: 0; background: transparent; color: inherit; }
                table { width: 100%; border-collapse: collapse; margin: 1.2em 0; }
                th, td { padding: .55em .7em; border: 1px solid var(--line); text-align: left; }
                th { background: var(--surface); }
                hr { border: 0; border-top: 1px solid var(--line); margin: 2em 0; }
                img { max-width: 100%; border-radius: 6px; }
                .json-heading { margin: 0 0 1.8em; padding: 1.4em 1.6em; border: 1px solid var(--line); border-radius: 8px; background: var(--surface); }
                .json-heading .eyebrow { color: var(--accent); font-size: .74em; font-weight: 700; letter-spacing: .12em; }
                .json-heading h1 { margin: .25em 0; padding: 0; border: 0; font-size: 1.75em; }
                .json-heading p { margin: 0; color: var(--muted); }
                .json-tree { display: grid; gap: 10px; }
                details.json-node, .json-field { border: 1px solid var(--line); border-radius: 6px; background: var(--page); }
                details.json-node > summary { display: flex; align-items: center; gap: 12px; padding: 12px 15px; cursor: pointer; list-style-position: inside; }
                .json-summary-key { color: var(--ink); font-weight: 650; }
                .json-summary-detail { color: var(--accent); font-weight: 600; }
                .json-type { margin-left: auto; color: var(--muted); font-size: .82em; white-space: nowrap; }
                .json-children { display: grid; gap: 8px; padding: 0 12px 12px; }
                .json-field { padding: 10px 13px; background: var(--surface); }
                .json-field-head { display: flex; gap: 12px; align-items: baseline; margin-bottom: 5px; }
                .json-field-key { color: var(--muted); font-size: .9em; font-weight: 650; }
                .json-value { overflow-wrap: anywhere; white-space: pre-wrap; }
                .json-string { color: var(--json-string); }
                .json-number { color: var(--json-number); font-weight: 650; }
                .json-boolean { color: var(--json-boolean); font-weight: 650; }
                .json-null { color: var(--muted); font-style: italic; }
                .json-array-item { display: grid; grid-template-columns: 28px minmax(0, 1fr); gap: 8px; align-items: start; }
                .json-index { padding-top: 12px; color: var(--muted); font: .8em "Cascadia Code", Consolas, monospace; text-align: right; }
                .json-source { margin-top: 18px; border-top: 1px solid var(--line); padding-top: 14px; }
                .json-source > summary { color: var(--muted); cursor: pointer; font-weight: 650; }
                .json-code-key { color: var(--accent); }
                .json-code-string { color: var(--json-string); }
                .json-code-number { color: var(--json-number); }
                .json-code-literal { color: var(--json-literal); }
                .json-error { color: #f85149 !important; font-weight: 600; }
                @media (max-width: 700px) { body { font-size: 14px; } main { margin: 8px; padding: 24px 18px 36px; } h1 { font-size: 1.8em; } }
              </style>
            </head>
            <body><main>{{body}}</main></body>
            </html>
            """;
        return html;
    }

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
