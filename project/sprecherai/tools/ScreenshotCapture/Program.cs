using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Input;
using SprecherAI.App;
using SprecherAI.App.ViewModels;
using SprecherAI.Application;
using SprecherAI.Infrastructure;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length is not (1 or 3 or 4))
        {
            Console.Error.WriteLine("Aufruf: dotnet run --project project/tools/ScreenshotCapture -- <Ausgabedatei.png> [Breite Höhe [Voice|Text|Klang|Output|Contribution|ContributionText|Library]]");
            return 2;
        }

        var outputPath = Path.GetFullPath(args[0]);
        var fixtureRoot = Path.Combine(Path.GetTempPath(), "SprecherAI-ScreenshotFixture", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/SprecherAI.App;component/Themes.xaml", UriKind.Absolute)
        });

        var viewModel = new MainViewModel(
            new FixturePaths(fixtureRoot),
            new FixtureApiKeyStore(),
            new FixtureElevenLabsApi(),
            new FixtureAudioExporter(), new JsonVoiceCatalogStore(new FixturePaths(fixtureRoot)), new WindowsAudioDurationReader(), new JsonVoiceFavoritesStore(new FixturePaths(fixtureRoot)));
        viewModel.InitializeAsync(CancellationToken.None).GetAwaiter().GetResult();
        viewModel.GenerationText = "Guten Tag. Das ist eine synthetische Beispielansage von SprecherAI.";
        viewModel.SelectedVoice = viewModel.Voices.First();
        viewModel.ToggleFavoriteAsync().GetAwaiter().GetResult();
        viewModel.SetFavoriteCommentAsync(viewModel.SelectedVoice!.VoiceId, "Ruhige Beispielstimme für Geschichten.").GetAwaiter().GetResult();
        GenerateFixtureAudio(viewModel);

        if (args.Length == 4 && args[3] is "Contribution" or "ContributionText" or "Library")
            return CaptureContribution(app, args, viewModel, fixtureRoot, outputPath);

        var window = new MainWindow(viewModel, new FixturePaths(fixtureRoot))
        {
            Width = args.Length >= 3 ? int.Parse(args[1]) : 1320,
            Height = args.Length >= 3 ? int.Parse(args[2]) : 1000,
            MinWidth = args.Length >= 3 ? Math.Min(640, int.Parse(args[1])) : 640,
            MinHeight = args.Length >= 3 ? Math.Min(480, int.Parse(args[2])) : 480,
            Left = -5000,
            Top = -5000,
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual
        };
        app.MainWindow = window;

        var exitCode = 0;
        window.ContentRendered += (_, _) => window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            try
            {
                VerifyVoiceSelection(window, viewModel);
                VerifyAdaptiveLayout(window);
                VerifyTextLimits(window, viewModel);
                window.SelectWorkspace(args.Length == 4 && args[3] == "Text");
                if (args.Length == 4 && args[3] == "Klang") ((TabControl)window.FindName("VoiceSettingsTabs")).SelectedIndex = 1;
                if (args.Length == 4 && args[3] == "Output") window.SelectOutputWorkspace();
                window.UpdateLayout();
                var width = (int)Math.Ceiling(window.ActualWidth);
                var height = (int)Math.Ceiling(window.ActualHeight);
                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(window);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = File.Create(outputPath);
                encoder.Save(stream);
                Console.WriteLine($"Screenshot gespeichert: {outputPath}");
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                exitCode = 1;
            }
            finally
            {
                window.Close();
                app.Shutdown(exitCode);
            }
        }));

        app.Run(window);
        if (Directory.Exists(fixtureRoot)) Directory.Delete(fixtureRoot, recursive: true);
        return exitCode;
    }

    private static void VerifyAdaptiveLayout(MainWindow window)
    {
        if (((Button)window.FindName("SettingsButton")).ActualHeight > ((RowDefinition)window.FindName("HeaderRow")).ActualHeight)
            throw new InvalidOperationException("Die Kopfzeile schneidet den Einstellungsknopf ab.");
        foreach (var text in new[] { false, true })
        {
            window.SelectWorkspace(text);
            window.UpdateLayout();
            window.UpdateAdaptiveLayout();
            window.UpdateLayout();
            var card = (Border)window.FindName(text ? "TextCard" : "VoiceCard");
            AssertControlsFit(card, window);
        }
        var tabs = (TabControl)window.FindName("VoiceSettingsTabs");
        window.SelectWorkspace(false);
        if (window.IsCompactLayout) tabs.SelectedIndex = 1;
        window.UpdateLayout();
        AssertControlsFit((Border)window.FindName("VoiceCard"), window);
        tabs.SelectedIndex = 0;
        if (window.IsTinyLayout) window.SelectOutputWorkspace();
        window.UpdateLayout();
        AssertControlsFit((Border)window.FindName("ActionFooter"), window);
        Console.WriteLine($"Adaptive WPF-Ansicht geprüft: {window.ActualWidth} × {window.ActualHeight}; kompakt: {window.IsCompactLayout}.");
    }

    private static void VerifyTextLimits(MainWindow window, MainViewModel model)
    {
        var text = model.GenerationText;
        model.SelectedModelId = "eleven_v4";
        var editor = (TextBox)window.FindName("GenerationTextBox");
        editor.Text = new string('ä', 10001);
        editor.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        if (model.GenerationText.Length != 10001 || model.CanGenerate || ((TextBox)window.FindName("FullTextEditor")).MaxLength != 0)
            throw new InvalidOperationException("Der Editor schneidet überlange Texte ab oder erlaubt eine ungültige Erzeugung.");
        model.SelectedModelId = "eleven_v3";
        if (editor.Text.Length != 10001 || model.GenerationTextLimit != 5000) throw new InvalidOperationException("Modellwechsel verwirft Text.");
        model.SelectedModelId = "eleven_v4"; model.GenerationText = text;
    }

    private static int CaptureContribution(Application app, string[] args, MainViewModel main, string root, string output)
    {
        var paths = new FixturePaths(root);
        var library = new JsonMediaLibrary(paths);
        var store = new JsonContributionStore(paths);
        var composer = new WindowsAudioCompositionService(paths, library, new WindowsAudioExporter());
        LibraryMedia ImportTone(string name, int frequency, double seconds, SpeechRecipe? recipe = null)
        {
            var file = Path.Combine(root, name + ".wav");
            using (var writer = new NAudio.Wave.WaveFileWriter(file, new NAudio.Wave.WaveFormat(44100, 16, 1)))
                for (var i = 0; i < 44100 * seconds; i++) writer.WriteSample((float)(.04 * Math.Sin(2 * Math.PI * frequency * i / 44100)));
            return library.ImportAsync(file, name, recipe, CancellationToken.None).GetAwaiter().GetResult();
        }
        var recipe = main.SpeechDraft! with { Text = "Guten Tag. Hier sind die Nachrichten.\n\nEs folgt unser synthetisches Beispiel für Wetter und Verkehr. Alle Aufnahmen dieser Vorschau wurden ausschließlich lokal mit Beispieldaten vorbereitet." };
        var intro = ImportTone("Nachrichten-Intro", 440, 2);
        var news = ImportTone("Nachrichten und Wetter", 660, 5, recipe);
        var outro = ImportTone("Nachrichten-Outro", 880, 2);
        var project = new ContributionProject(Guid.NewGuid(), "Nachrichten · Beispielbeitrag",
        [
            new(Guid.NewGuid(), intro.Name, intro.Id, Transition: AudioTransition.Crossfade, TransitionSeconds: .15),
            new(Guid.NewGuid(), news.Name, news.Id, recipe, Transition: AudioTransition.Pause, TransitionSeconds: .25),
            new(Guid.NewGuid(), outro.Name, outro.Id)
        ]);
        store.SaveAsync(project, CancellationToken.None).GetAwaiter().GetResult();
        var model = new ContributionViewModel(library, store, composer,
            new ContributionSpeechService(paths, new FixtureApiKeyStore(), new FixtureElevenLabsApi(), library), main.ContributionVoices, recipe);
        var window = new ContributionWindow(model, paths)
        {
            Width = int.Parse(args[1]), Height = int.Parse(args[2]),
            MinWidth = Math.Min(640, int.Parse(args[1])), MinHeight = Math.Min(520, int.Parse(args[2])),
            IsOffscreenCapture = true,
            Left = -5000, Top = -5000, ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual
        };
        app.MainWindow = window;
        var exitCode = 0;
        window.ContentRendered += (_, _) => window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(async () =>
        {
            try
            {
                if (!await window.Initialization) throw new InvalidOperationException(model.Status);
                model.LoadProject(project);
                window.UpdateLayout();
                if (model.IsDirty) throw new InvalidOperationException("Das Öffnen eines Beitrags verändert seine Einstellungen.");
                var selector = (ComboBox)window.FindName("TransitionSelector");
                selector.SelectedValue = AudioTransition.Pause;
                selector.GetBindingExpression(System.Windows.Controls.Primitives.Selector.SelectedValueProperty)!.UpdateSource();
                if (model.SelectedPart?.Transition != AudioTransition.Pause || model.SelectedPart.TransitionSeconds != .25)
                    throw new InvalidOperationException("Die Übergangsauswahl funktioniert nicht.");
                selector.SelectedValue = AudioTransition.Crossfade;
                selector.GetBindingExpression(System.Windows.Controls.Primitives.Selector.SelectedValueProperty)!.UpdateSource();
                if (model.SelectedPart.TransitionSeconds != .15) throw new InvalidOperationException("Die Überblendungsdauer fehlt.");
                model.SelectedPart = model.Parts[1];
                window.UpdateLayout();
                var outerTabs = (TabControl)window.FindName("ContributionTabs");
                var detailTabs = Descendants(window).OfType<TabControl>().Single(t => t != outerTabs);
                detailTabs.SelectedIndex = 1;
                window.UpdateLayout();
                var textEditor = (TextBox)window.FindName("PartTextEditor");
                if (textEditor.Text != recipe.Text || !textEditor.Focusable || !textEditor.IsTabStop)
                    throw new InvalidOperationException("Der Texteditor zeigt nicht den ausgewählten Teil oder ist nicht fokussierbar.");
                textEditor.Text += " Geänderter Entwurf.";
                textEditor.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                if (!model.SelectedPart.AudioLabel.Contains("geändert")) throw new InvalidOperationException("Eine veraltete Aufnahme wird nicht gekennzeichnet.");
                var voiceSelector = Descendants(window).OfType<ComboBox>().Single(c => System.Windows.Automation.AutomationProperties.GetName(c) == "Stimme des Beitragsteils");
                var modelSelector = Descendants(window).OfType<ComboBox>().Single(c => System.Windows.Automation.AutomationProperties.GetName(c) == "Modell des Beitragsteils");
                if ((string?)voiceSelector.SelectedValue != recipe.VoiceId || (string?)modelSelector.SelectedValue != recipe.ModelId)
                    throw new InvalidOperationException("Gespeicherte Stimme oder Modell fehlen in der Oberfläche.");
                window.UpdateLayout();
                if (!Descendants(modelSelector).OfType<TextBlock>().Any(t => t.Text == "Ausdrucksvoll") ||
                    !Descendants(voiceSelector).OfType<TextBlock>().Any(t => t.Text.Contains("Anna", StringComparison.Ordinal)))
                    throw new InvalidOperationException("Stimme oder Modell zeigen interne Datensätze statt lesbarer Namen.");
                modelSelector.SelectedValue = "eleven_v3";
                modelSelector.GetBindingExpression(System.Windows.Controls.Primitives.Selector.SelectedValueProperty)!.UpdateSource();
                if (model.SelectedPart.ModelId != "eleven_v3" || !model.SelectedPart.Text.EndsWith("Geänderter Entwurf.", StringComparison.Ordinal))
                    throw new InvalidOperationException("Modellwechsel im Beitrag erhält den Text nicht.");
                model.SelectedPart.ModelId = recipe.ModelId;
                model.SelectedPart.Text = recipe.Text;
                detailTabs.SelectedIndex = args[3] == "ContributionText" ? 1 : 0;
                await model.SaveAsync(CancellationToken.None);
                model.Format = "WAV";
                await model.PreviewAsync(false, CancellationToken.None);
                var previewPath = model.PreviewFile!;
                var exported = Path.Combine(root, "Beispielbeitrag.wav");
                await model.ExportAsync(exported, CancellationToken.None);
                if (!File.ReadAllBytes(previewPath).SequenceEqual(File.ReadAllBytes(exported))) throw new InvalidOperationException("Vorschau und Export weichen voneinander ab.");
                // Hörprobe bleibt als internes QA-Artefakt außerhalb des Nutzerprofils erhalten.
                var hearingExample = Path.Combine(AppContext.BaseDirectory, "beitrag-hoerprobe.wav");
                File.Copy(exported, hearingExample, true);
                Console.WriteLine($"Synthetische Hörprobe: {hearingExample}");
                ((TabControl)window.FindName("ContributionTabs")).SelectedIndex = args[3] == "Library" ? 1 : 0;
                window.UpdateLayout();
                if (((ListBox)window.FindName("PartsList")).ActualHeight < 80)
                    throw new InvalidOperationException($"Die Teileliste hat zu wenig nutzbare Höhe: {((ListBox)window.FindName("PartsList")).ActualHeight}.");
                foreach (var element in Descendants(window).OfType<FrameworkElement>().Where(e => e.IsVisible && e is Button or ComboBox))
                {
                    var scrollable = false;
                    for (var parent = VisualTreeHelper.GetParent(element); parent is not null; parent = VisualTreeHelper.GetParent(parent))
                        if (parent is ScrollViewer) { scrollable = true; break; }
                    if (scrollable) continue;
                    var bounds = element.TransformToAncestor(window).TransformBounds(new Rect(element.RenderSize));
                    if (bounds.Left < 0 || bounds.Top < 0 || bounds.Right > window.ActualWidth || bounds.Bottom > window.ActualHeight)
                        throw new InvalidOperationException($"Beitragsbedienelement außerhalb des Fensters: {element.Name}.");
                }
                var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(window);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = File.Create(output); encoder.Save(stream);
                Console.WriteLine("Beitragsfenster geprüft: Übergänge, Entwurfserhalt, lokaler Export und Fenstergrenzen.");
            }
            catch (Exception exception) { Console.Error.WriteLine(exception); exitCode = 1; }
            finally { model.LoadProject(project); window.Close(); app.Shutdown(exitCode); }
        }));
        app.Run(window);
        if (Directory.Exists(root)) Directory.Delete(root, true);
        return exitCode;
    }

    private static void AssertControlsFit(Border card, MainWindow window)
    {
        foreach (var element in Descendants(card).OfType<FrameworkElement>().Where(element => element.IsVisible && element is Control))
        {
            if (element is ScrollViewer scroll && !HasTextOrComboAncestor(scroll))
                throw new InvalidOperationException("Eine Scrollfläche außerhalb von Listen oder Textfeldern ist vorhanden.");
            if (element is not (Button or TextBox or ComboBox or Slider or CheckBox)) continue;
            var bounds = element.TransformToAncestor(card).TransformBounds(new Rect(element.RenderSize));
            if (bounds.Left < -1 || bounds.Top < -1 || bounds.Right > card.ActualWidth + 1 || bounds.Bottom > card.ActualHeight + 1)
                throw new InvalidOperationException($"Bedienelement außerhalb der Karte: {element.Name} ({bounds}) bei {window.ActualWidth} × {window.ActualHeight}.");
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private static bool HasTextOrComboAncestor(DependencyObject element)
    {
        for (var parent = VisualTreeHelper.GetParent(element); parent is not null; parent = VisualTreeHelper.GetParent(parent))
            if (parent is TextBox or ComboBox) return true;
        return false;
    }

    private static void VerifyVoiceSelection(MainWindow window, MainViewModel model)
    {
        var purpose = (ComboBox)window.FindName("VoicePurposeSelector");
        var search = (TextBox)window.FindName("VoiceNameSearch");
        var voices = (ComboBox)window.FindName("VoiceSelector");
        var selected = model.SelectedVoice;
        purpose.SelectedItem = "Nachrichten";
        search.Text = "zOr";
        search.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        window.UpdateLayout();
        if (voices.Items.Count != 1 || ((VoiceOption)voices.Items[0]).VoiceId != "synthetic-z")
            throw new InvalidOperationException("Dropdown und Namenssuche filtern die WPF-Stimmenauswahl nicht gemeinsam.");
        search.Text = "Keine passende Stimme";
        search.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        if (voices.Items.Count != 0 || model.SelectedVoice is not null || model.CanGenerate)
            throw new InvalidOperationException("Die leere Stimmenauswahl enthält noch eine aktive Stimme.");
        search.Text = "";
        search.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        purpose.SelectedItem = VoiceCatalog.AllPurposes;
        model.SelectedVoice = selected;
        window.UpdateLayout();
        if (voices.Items.Count != 2 || ((VoiceOption)voices.Items[0]).VoiceId != "synthetic-a" ||
            !Equals(voices.SelectedItem, selected) || !System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(search).GetName().Contains("Namen"))
            throw new InvalidOperationException("Alphabetische Sortierung, Auswahl oder zugänglicher Suchfeldname fehlen.");
        FocusManager.SetFocusedElement(window, search);
        if (!search.Focusable || !search.IsTabStop || FocusManager.GetFocusedElement(window) != search)
            throw new InvalidOperationException("Die Namenssuche ist nicht über die Tastatur fokussierbar.");
        FocusManager.SetFocusedElement(window, null);
        Console.WriteLine("WPF-Prüfung bestanden: kombinierter Filter, Suche, leere Treffer, A–Z, Auswahl und logischer Fokus.");
        if (((TextBlock)window.FindName("AudioDurationLabel")).Text != "Dauer: 03:27" ||
            ((Button)window.FindName("PausePlaybackButton")).IsEnabled)
            throw new InvalidOperationException("Audiodauer oder anfänglicher Pausenzustand sind falsch.");
        if (model.SelectedVoice?.IsFavorite != true || !model.SelectedVoice.HoverText.Contains("Ruhige Beispielstimme"))
            throw new InvalidOperationException("Favoritenstern oder Kommentar fehlen.");
    }

    private static void GenerateFixtureAudio(MainViewModel model)
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(model.IsProcessing) && !model.IsProcessing) completed.TrySetResult();
        }
        model.PropertyChanged += Changed;
        try
        {
            model.GenerateCommand.Execute(null);
            completed.Task.WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
            if (!model.HasPreview || model.AudioDurationText != "Dauer: 03:27")
                throw new InvalidOperationException("Das synthetische Audiobeispiel konnte nicht vorbereitet werden.");
        }
        finally { model.PropertyChanged -= Changed; }
    }

    private sealed class FixturePaths(string root) : IPathProvider
    {
        public string Root { get; } = root;
        public string Projects => Path.Combine(Root, "projects");
        public string Logs => Path.Combine(Root, "logs");
        public string Output => Path.Combine(Root, "output");
    }

    private sealed class FixtureApiKeyStore : IApiKeyStore
    {
        public Task SaveAsync(string apiKey, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<string?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult<string?>("synthetic-demo-key");
        public Task DeleteAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FixtureElevenLabsApi : IElevenLabsApi
    {
        public Task<VoicePage> SearchVoicesAsync(string apiKey, string query, string? pageToken, CancellationToken cancellationToken)
        {
            IReadOnlyList<VoiceOption> voices =
            [
                new("synthetic-z", "Zora – Beispielstimme", "premade", "de", "Hochdeutsch", null, "Für Nachrichten.", "news"),
                new("synthetic-a", "Anna – Beispielstimme", "premade", "de", "Hochdeutsch", null, "Warm und klar. Für Geschichten und Podcasts.", "narrative_story")
            ];
            return Task.FromResult(new VoicePage(voices, null, voices.Count));
        }

        public Task<SpeechOutput> GenerateAsync(string apiKey, string voiceId, string modelId, string text,
            SpeechVoiceSettings settings, string outputPath, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            var wavePath = Path.ChangeExtension(outputPath, ".wav");
            using var writer = new NAudio.Wave.WaveFileWriter(wavePath, new NAudio.Wave.WaveFormat(8000, 16, 1));
            writer.Write(new byte[207 * 8000 * 2]);
            return Task.FromResult(new SpeechOutput(wavePath));
        }
    }

    private sealed class FixtureAudioExporter : IAudioExporter
    {
        public Task ExportWavAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken) =>
            throw new NotSupportedException("Die Screenshot-Fixture exportiert keine Audiodateien.");
        public Task ExportMp3Async(string sourcePath, string destinationPath, CancellationToken cancellationToken) =>
            throw new NotSupportedException("Die Screenshot-Fixture exportiert keine Audiodateien.");
        public Task ExportFlacAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken) =>
            throw new NotSupportedException("Die Screenshot-Fixture exportiert keine Audiodateien.");
    }
}
