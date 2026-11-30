using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;
using SprecherAI.Application;
using SprecherAI.App.ViewModels;

namespace SprecherAI.App;

public partial class ContributionWindow : Window
{
    private readonly ContributionViewModel model;
    private readonly IPathProvider paths;
    private readonly Func<(string? Path, SpeechRecipe? Speech)>? currentRecording;
    private readonly PlaybackSession playback;
    private Task<bool> operation = Task.FromResult(true);
    private bool allowClose;
    private bool closing;
    private bool playingPart;
    public Task<bool> Initialization { get; private set; } = Task.FromResult(true);
    public bool IsOffscreenCapture { get; set; }

    public ContributionWindow(ContributionViewModel model, IPathProvider paths, Func<(string?, SpeechRecipe?)>? currentRecording = null)
    {
        InitializeComponent();
        this.model = model; this.paths = paths; this.currentRecording = currentRecording;
        DataContext = model;
        playback = new(new AudioDevice(AudioPlayer));
        PauseButton.SetBinding(IsEnabledProperty, new Binding(nameof(PlaybackSession.CanPause)) { Source = playback });
        model.StopPlaybackRequested += StopPlayback;
        // Der Übergangs-Selektor erbt den ausgewählten Teil als Datenkontext.
        TransitionSelector.Items.Add(new ComboBoxItem { Content = "Direkt anschließen", Tag = AudioTransition.Direct });
        TransitionSelector.Items.Add(new ComboBoxItem { Content = "Pause", Tag = AudioTransition.Pause });
        TransitionSelector.Items.Add(new ComboBoxItem { Content = "Überblendung", Tag = AudioTransition.Crossfade });
        Loaded += async (_, _) =>
        {
            if (!IsOffscreenCapture)
            {
                var area = SystemParameters.WorkArea;
                MinWidth = Math.Min(MinWidth, area.Width - 24); MinHeight = Math.Min(MinHeight, area.Height - 24);
                Width = Math.Min(Width, area.Width - 24); Height = Math.Min(Height, area.Height - 24);
            }
            Initialization = RunAsync(model.InitializeAsync, false);
            await Initialization;
        };
        SizeChanged += (_, _) =>
        {
            var compact = ActualHeight < 650;
            ContributionRoot.Margin = new Thickness(compact ? 12 : 20);
            ContributionTitle.FontSize = compact ? 20 : 24;
            ContributionSubtitle.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            AddPartButton.Content = compact ? "Sprache +" : "Sprachbeitrag hinzufügen";
            CurrentPartButton.Content = compact ? "Aufnahme +" : "Aktuelle Aufnahme";
            AddPartButton.Padding = CurrentPartButton.Padding = compact ? new Thickness(8, 5, 8, 5) : new Thickness(14, 8, 14, 8);
        };
        Closing += WindowClosing;
        Closed += (_, _) => { model.StopPlaybackRequested -= StopPlayback; StopPlayback(); model.Dispose(); };
    }

    private void StopPlayback() { playback.Stop(); AudioPlayer.Close(); }
    private async Task<bool> RunAsync(Func<CancellationToken, Task> action, bool validate = true)
    {
        if (validate && HasInvalidInput(this)) { model.Status = "Bitte die rot markierten Zahlenfelder korrigieren."; return false; }
        operation = model.ExecuteAsync(action);
        return await operation;
    }

    private static bool HasInvalidInput(DependencyObject root)
    {
        if (Validation.GetHasError(root)) return true;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (HasInvalidInput(VisualTreeHelper.GetChild(root, i))) return true;
        return false;
    }

    private async Task<bool> SavePendingAsync()
    {
        if (!model.IsDirty) return true;
        var answer = MessageBox.Show(this, "Änderungen am Beitrag vorher speichern?", "Beitrag speichern", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return answer == MessageBoxResult.No || answer == MessageBoxResult.Yes && await RunAsync(model.SaveAsync);
    }

    private async void NewClicked(object sender, RoutedEventArgs e) { if (await SavePendingAsync()) model.NewProject(); }
    private async void OpenClicked(object sender, RoutedEventArgs e)
    {
        if (SavedProjectSelector.SelectedItem is not ContributionProject project) { model.Status = "Bitte einen gespeicherten Beitrag auswählen."; return; }
        if (await SavePendingAsync()) model.LoadProject(project);
    }
    private async void SaveClicked(object sender, RoutedEventArgs e) => await RunAsync(model.SaveAsync);
    private async void AddSpeechClicked(object sender, RoutedEventArgs e) => await RunAsync(_ => { model.AddSpeech(); return Task.CompletedTask; });
    private async void AddCurrentClicked(object sender, RoutedEventArgs e)
    {
        var current = currentRecording?.Invoke();
        if (current?.Path is not { } path) { model.Status = "Im Hauptfenster ist noch keine Aufnahme vorhanden."; return; }
        await RunAsync(token => model.ImportAsync(path, current.Value.Speech, token));
    }
    private async void ImportClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Audiodateien|*.mp3;*.wav;*.flac", Multiselect = true, Title = "Jingles oder Aufnahmen importieren" };
        if (dialog.ShowDialog(this) != true) return;
        await RunAsync(async token => { foreach (var path in dialog.FileNames) await model.ImportAsync(path, null, token); });
    }
    private void AddLibraryClicked(object sender, RoutedEventArgs e)
    {
        if (LibraryList.SelectedItem is LibraryMedia media) { model.AddFromLibrary(media); ContributionTabs.SelectedIndex = 0; }
        else model.Status = "Bitte einen Bibliothekseintrag auswählen.";
    }
    private void RemoveClicked(object sender, RoutedEventArgs e) => model.RemoveSelected();
    private void MoveUpClicked(object sender, RoutedEventArgs e) => model.MoveSelected(-1);
    private void MoveDownClicked(object sender, RoutedEventArgs e) => model.MoveSelected(1);
    private void SingClicked(object sender, RoutedEventArgs e)
    {
        PartTextEditor.SelectedText = "[sings] "; PartTextEditor.CaretIndex = PartTextEditor.SelectionStart + 8; PartTextEditor.Focus();
        PartTextEditor.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }
    private async void GenerateClicked(object sender, RoutedEventArgs e)
    {
        if (model.SelectedPart is not { } part) return;
        var confirmed = !part.HasAudio || MessageBox.Show(this,
            "Nur diesen Teil neu erzeugen? Das verbraucht erneut ElevenLabs-Credits. Die bisherige Aufnahme bleibt in der Bibliothek.",
            "Kostenpflichtig neu erzeugen?", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        if (confirmed) await RunAsync(token => model.GenerateSelectedAsync(true, token));
    }
    private async void PreviewPartClicked(object sender, RoutedEventArgs e)
    { if (await RunAsync(token => model.PreviewAsync(true, token)) && model.PreviewFile is { } path) { playingPart = true; playback.Play(path); } }
    private async void PreviewClicked(object sender, RoutedEventArgs e)
    {
        if (playback.IsPaused && !playingPart) { playback.Resume(); return; }
        if (await RunAsync(token => model.PreviewAsync(false, token)) && model.PreviewFile is { } path) { playingPart = false; playback.Play(path); }
    }
    private void PauseClicked(object sender, RoutedEventArgs e) => playback.Pause();
    private void CancelClicked(object sender, RoutedEventArgs e) => model.Cancel();
    private async void ExportClicked(object sender, RoutedEventArgs e)
    {
        var fileName = string.Concat(model.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var extension = model.Format.ToLowerInvariant();
        var dialog = new SaveFileDialog { Title = "Gesamten Beitrag exportieren", FileName = fileName + "." + extension,
            Filter = $"{model.Format}|*.{extension}", DefaultExt = extension, InitialDirectory = paths.Output, OverwritePrompt = true };
        if (dialog.ShowDialog(this) == true) await RunAsync(token => model.ExportAsync(dialog.FileName, token));
    }
    private void MediaOpened(object sender, RoutedEventArgs e) => playback.Opened();
    private void MediaEnded(object sender, RoutedEventArgs e) => playback.Ended();
    private void MediaFailed(object sender, ExceptionRoutedEventArgs e) { StopPlayback(); model.Status = $"Wiedergabe fehlgeschlagen: {e.ErrorException.Message}"; }

    private async void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (allowClose) return;
        if (!model.IsBusy && !model.IsDirty) return;
        e.Cancel = true;
        if (closing) return;
        closing = true;
        try
        {
            if (model.IsBusy) { model.Cancel(); await operation; }
            if (await SavePendingAsync()) { allowClose = true; _ = Dispatcher.BeginInvoke(new Action(Close)); }
        }
        finally { closing = false; }
    }

    private sealed class AudioDevice(MediaElement element) : IPlaybackDevice
    {
        public Uri? Source { get => element.Source; set => element.Source = value; }
        public TimeSpan Position { get => element.Position; set => element.Position = value; }
        public void Play() => element.Play(); public void Pause() => element.Pause(); public void Stop() => element.Stop();
    }
}
