using System.Windows;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Net.Http;
using SprecherAI.App.ViewModels;
using SprecherAI.Application;

namespace SprecherAI.App;

public partial class MainWindow : Window
{
    private static readonly HttpClient PreviewClient = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly IPathProvider paths;
    public PlaybackSession Playback { get; }
    public Func<ContributionViewModel>? ContributionFactory { get; set; }
    private int workspacePage;
    private bool adaptiveLayoutQueued;
    public bool IsCompactLayout { get; private set; }
    public bool IsTinyLayout { get; private set; }

    public MainWindow(MainViewModel viewModel, IPathProvider paths)
    {
        InitializeComponent();
        Playback = new PlaybackSession(new WpfPlaybackDevice(AudioPlayer));
        PlaybackButton.SetBinding(System.Windows.Controls.ContentControl.ContentProperty, new System.Windows.Data.Binding(nameof(PlaybackSession.PlayButtonText)) { Source = Playback });
        PausePlaybackButton.SetBinding(IsEnabledProperty, new System.Windows.Data.Binding(nameof(PlaybackSession.CanPause)) { Source = Playback });
        DataContext = viewModel;
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.HasPreview) && viewModel.HasPreview && IsTinyLayout) SelectOutputWorkspace();
        };
        this.paths = paths;
        SourceInitialized += (_, _) => ApplyDarkTitleBar();
        SizeChanged += (_, _) => QueueAdaptiveLayout();
        Loaded += (_, _) =>
        {
            if (ShowInTaskbar)
            {
                var area = SystemParameters.WorkArea;
                var availableWidth = Math.Max(320, area.Width - 24);
                var availableHeight = Math.Max(320, area.Height - 24);
                MinWidth = Math.Min(MinWidth, availableWidth);
                MinHeight = Math.Min(MinHeight, availableHeight);
                Width = Math.Min(Width, availableWidth);
                Height = Math.Min(Height, availableHeight);
            }
            QueueAdaptiveLayout();
        };
        viewModel.ConfirmRegeneration = () => MessageBox.Show(this,
            "Eine neue Spracherzeugung verbraucht erneut ElevenLabs-Credits. Jetzt neu erzeugen? Die bisherige Aufnahme bleibt gespeichert.",
            "Kostenpflichtig neu erzeugen?", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        Closed += (_, _) => { viewModel.CancelVoiceLoading(); Playback.Stop(); };
    }

    private void QueueAdaptiveLayout()
    {
        if (adaptiveLayoutQueued) return;
        adaptiveLayoutQueued = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            adaptiveLayoutQueued = false;
            UpdateAdaptiveLayout();
        }));
    }

    public void SelectWorkspace(bool showText)
    {
        workspacePage = showText ? 1 : 0;
        UpdateAdaptiveLayout();
    }

    public void SelectOutputWorkspace() { workspacePage = 2; UpdateAdaptiveLayout(); }

    private void ShowVoiceWorkspaceClicked(object sender, RoutedEventArgs e) => SelectWorkspace(false);
    private void ShowTextWorkspaceClicked(object sender, RoutedEventArgs e) => SelectWorkspace(true);
    private void ShowOutputWorkspaceClicked(object sender, RoutedEventArgs e) => SelectOutputWorkspace();

    public void UpdateAdaptiveLayout()
    {
        if (DataContext is not MainViewModel model || ActualWidth <= 0 || ActualHeight <= 0) return;
        var shortWindow = ActualHeight < 700;
        ContributionsButton.Content = ActualWidth < 700 ? "Beiträge" : "Beitrag zusammenstellen";
        IsTinyLayout = ActualHeight < 480;
        if (!IsTinyLayout && workspacePage == 2) workspacePage = 1;
        var textWorkspace = workspacePage == 1;
        IsCompactLayout = ActualWidth < 1180 || ActualHeight < 800;
        LayoutRoot.Margin = shortWindow ? new Thickness(12, 10, 12, 10) : new Thickness(24, 18, 24, 18);
        HeaderRow.Height = new GridLength(shortWindow ? 40 : 58);
        HeaderGap.Height = new GridLength(IsTinyLayout ? 6 : shortWindow ? 8 : 12);
        BrandImage.Width = BrandImage.Height = IsTinyLayout ? 28 : 36;
        HeaderSubtitle.Visibility = shortWindow ? Visibility.Collapsed : Visibility.Visible;
        FooterTitle.Visibility = shortWindow ? Visibility.Collapsed : Visibility.Visible;
        WorkspaceNavigation.Visibility = IsCompactLayout ? Visibility.Visible : Visibility.Collapsed;
        OutputWorkspaceButton.Visibility = IsTinyLayout ? Visibility.Visible : Visibility.Collapsed;
        WorkspaceGrid.Visibility = IsTinyLayout && workspacePage == 2 ? Visibility.Collapsed : Visibility.Visible;
        System.Windows.Controls.Grid.SetRow(ActionFooter, IsTinyLayout ? 1 : 2);
        ActionFooter.Visibility = !IsTinyLayout || workspacePage == 2 ? Visibility.Visible : Visibility.Collapsed;
        ActionFooter.Margin = IsTinyLayout ? new Thickness(0) : new Thickness(0, 10, 0, 0);
        ActionFooter.VerticalAlignment = IsTinyLayout ? VerticalAlignment.Top : VerticalAlignment.Stretch;
        VoiceCard.Padding = TextCard.Padding = new Thickness(shortWindow ? 12 : 18);
        VoiceColumn.Width = new GridLength(IsCompactLayout ? 1 : 0.92, GridUnitType.Star);
        WorkspaceGap.Width = new GridLength(IsCompactLayout ? 0 : 18);
        TextColumn.Width = IsCompactLayout ? new GridLength(0) : new GridLength(1.08, GridUnitType.Star);
        System.Windows.Controls.Grid.SetColumn(TextCard, IsCompactLayout ? 0 : 2);
        VoiceCard.Visibility = !IsCompactLayout || !textWorkspace ? Visibility.Visible : Visibility.Collapsed;
        TextCard.Visibility = !IsCompactLayout || textWorkspace ? Visibility.Visible : Visibility.Collapsed;
        VoiceWorkspaceButton.BorderBrush = (System.Windows.Media.Brush)FindResource(workspacePage == 0 ? "AccentBrush" : "ControlBorderBrush");
        TextWorkspaceButton.BorderBrush = (System.Windows.Media.Brush)FindResource(textWorkspace ? "AccentBrush" : "ControlBorderBrush");
        OutputWorkspaceButton.BorderBrush = (System.Windows.Media.Brush)FindResource(workspacePage == 2 ? "AccentBrush" : "ControlBorderBrush");
        if (IsCompactLayout && WideSoundSettings.Content is not null)
        {
            WideSoundSettings.Content = null;
            SoundSettingsTab.Content = SoundSettings;
            SoundSettingsTab.Visibility = Visibility.Visible;
        }
        else if (!IsCompactLayout && SoundSettingsTab.Content is not null)
        {
            VoiceSettingsTabs.SelectedIndex = 0;
            SoundSettingsTab.Content = null;
            WideSoundSettings.Content = SoundSettings;
            SoundSettingsTab.Visibility = Visibility.Collapsed;
        }
        WideSoundSettings.Visibility = IsCompactLayout ? Visibility.Collapsed : Visibility.Visible;

        var directionWidth = Math.Max(220, IsCompactLayout ? ActualWidth - 80 : (ActualWidth - 70) * 0.54 - 40);
        FullDirections.Visibility = Visibility.Hidden;
        FullDirections.Measure(new Size(directionWidth, double.PositiveInfinity));
        var available = TextCard.ActualHeight > 0 ? TextCard.ActualHeight - 36 : ActualHeight - 290;
        var showAllDirections = FullDirections.DesiredSize.Height + 150 <= available;
        FullDirections.Visibility = showAllDirections ? Visibility.Visible : Visibility.Collapsed;
        PagedDirections.Visibility = showAllDirections ? Visibility.Collapsed : Visibility.Visible;
        var pageSize = ActualHeight < 600 ? 4 : ActualHeight < 800 ? 6 : 8;
        model.SetDirectionLayout(pageSize, directionWidth >= 540 ? 3 : 2);
    }

    private void ApplyDarkTitleBar()
    {
        var handle = new WindowInteropHelper(this).Handle;
        var dark = 1;
        if (DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int)) != 0)
            _ = DwmSetWindowAttribute(handle, 19, ref dark, sizeof(int));
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);

    private void HelpClicked(object sender, RoutedEventArgs e)
    {
        new HelpWindow { Owner = this }.ShowDialog();
    }

    private void ContributionsClicked(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel model || ContributionFactory is null) return;
        Playback.Stop();
        new ContributionWindow(ContributionFactory(), paths, () => (model.PreviewFile, model.LastGeneratedSpeech)) { Owner = this }.ShowDialog();
    }

    private void SettingsClicked(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
            new ApiSettingsWindow(viewModel) { Owner = this }.ShowDialog();
    }

    private async void FavoriteClicked(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel model || model.SelectedVoice is null) return;
        var wasFavorite = model.SelectedVoice.IsFavorite;
        if (await model.ToggleFavoriteAsync() && !wasFavorite) EditFavoriteCommentClicked(sender, e);
    }

    private async void EditFavoriteCommentClicked(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel model || model.SelectedVoice is not { IsFavorite: true } voice) return;
        var dialog = new FavoriteCommentWindow(voice.FavoriteComment) { Owner = this };
        if (dialog.ShowDialog() == true) await model.SetFavoriteCommentAsync(voice.VoiceId, dialog.Comment);
    }

    private void GenerationTextBoxMouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        FullTextOverlay.Visibility = Visibility.Visible;
        FullTextEditor.CaretIndex = Math.Clamp(GenerationTextBox.CaretIndex, 0, FullTextEditor.Text.Length);
        FullTextEditor.SelectionLength = Math.Clamp(GenerationTextBox.SelectionLength, 0,
            FullTextEditor.Text.Length - FullTextEditor.CaretIndex);
        FullTextEditor.Focus();
    }

    private void CloseFullTextViewClicked(object sender, RoutedEventArgs e)
    {
        var caretIndex = FullTextEditor.CaretIndex;
        var selectionLength = FullTextEditor.SelectionLength;
        FullTextOverlay.Visibility = Visibility.Collapsed;
        GenerationTextBox.Focus();
        GenerationTextBox.CaretIndex = Math.Clamp(caretIndex, 0, GenerationTextBox.Text.Length);
        GenerationTextBox.SelectionLength = Math.Clamp(selectionLength, 0,
            GenerationTextBox.Text.Length - GenerationTextBox.CaretIndex);
    }

    private void PlayClicked(object sender, RoutedEventArgs e)
    {
        if (Playback.IsPaused) { Playback.Resume(); return; }
        if (DataContext is not MainViewModel viewModel || string.IsNullOrWhiteSpace(viewModel.PreviewFile) || !File.Exists(viewModel.PreviewFile)) return;
        QueuePlayback(viewModel.PreviewFile);
    }

    private async void VoicePreviewClicked(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel || !Uri.TryCreate(viewModel.SelectedVoice?.PreviewUrl, UriKind.Absolute, out var previewUri) || previewUri.Scheme != Uri.UriSchemeHttps) return;
        viewModel.ReportStatus("Stimmprobe wird vorbereitet …");
        try
        {
            var cacheDirectory = Path.Combine(paths.Root, "cache", "voice-previews");
            Directory.CreateDirectory(cacheDirectory);
            var fileName = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(previewUri.AbsoluteUri))) + ".mp3";
            var previewPath = Path.Combine(cacheDirectory, fileName);
            if (!File.Exists(previewPath) || new FileInfo(previewPath).Length < 100)
            {
                using var response = await PreviewClient.GetAsync(previewUri, HttpCompletionOption.ResponseHeadersRead);
                response.EnsureSuccessStatusCode();
                var audio = await response.Content.ReadAsByteArrayAsync();
                if (audio.Length < 100) throw new InvalidDataException("Die Stimmprobe ist leer oder unvollständig.");
                var temporaryPath = previewPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    await File.WriteAllBytesAsync(temporaryPath, audio);
                    File.Move(temporaryPath, previewPath, true);
                }
                finally
                {
                    if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
                }
            }
            QueuePlayback(previewPath);
            viewModel.ReportStatus($"Stimmprobe: {viewModel.SelectedVoice.Name}");
        }
        catch (Exception exception)
        {
            viewModel.ReportStatus($"Stimmprobe konnte nicht geladen werden: {exception.Message}");
        }
    }

    private void QueuePlayback(string filePath)
    {
        Playback.Play(filePath);
    }

    private void PausePlaybackClicked(object sender, RoutedEventArgs e) => Playback.Pause();

    private void AudioPlayerMediaOpened(object sender, RoutedEventArgs e)
    {
        Playback.Opened();
    }

    private void AudioPlayerMediaEnded(object sender, RoutedEventArgs e) => Playback.Ended();

    private void AudioPlayerMediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        Playback.Stop();
        if (DataContext is MainViewModel viewModel)
            viewModel.ReportStatus($"Audio konnte nicht abgespielt werden: {e.ErrorException.Message}");
    }

    private sealed class WpfPlaybackDevice(System.Windows.Controls.MediaElement element) : IPlaybackDevice
    {
        public Uri? Source { get => element.Source; set => element.Source = value; }
        public TimeSpan Position { get => element.Position; set => element.Position = value; }
        public void Play() => element.Play();
        public void Pause() => element.Pause();
        public void Stop() => element.Stop();
    }

    private void InsertDirectionTagClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string tag } || string.IsNullOrWhiteSpace(tag)) return;
        var text = GenerationTextBox.Text ?? string.Empty;
        var start = GenerationTextBox.SelectionStart;
        var length = GenerationTextBox.SelectionLength;
        var insertion = tag + " ";
        GenerationTextBox.Text = text[..start] + insertion + text[(start + length)..];
        GenerationTextBox.CaretIndex = start + insertion.Length;
        GenerationTextBox.Focus();
        GenerationTextBox.ScrollToLine(GenerationTextBox.GetLineIndexFromCharacterIndex(GenerationTextBox.CaretIndex));
    }
}
