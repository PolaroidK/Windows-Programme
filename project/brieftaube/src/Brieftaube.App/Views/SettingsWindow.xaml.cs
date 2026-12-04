using System.Globalization;
using System.Windows;
using Brieftaube.Core.Auth;
using Brieftaube.Core.Delivery;
using Brieftaube.Core.GitHub;
using Brieftaube.Core.Storage;

namespace Brieftaube.App.Views;

/// <summary>Einstellungen und Ersteinrichtung: Anmeldung, Repository-Auswahl, Ablageort, Abstand, Autostart, UserApp-Freigabe.</summary>
public partial class SettingsWindow : Window
{
    private readonly App _app;
    private readonly bool _setup;
    private CancellationTokenSource? _signIn;
    private List<Choice> _repositories = [];
    private readonly List<Choice> _userApps;

    public sealed class Choice(string key, string label, bool included)
    {
        public string Key { get; } = key;
        public string Label { get; } = label;
        public bool Included { get; set; } = included;
    }

    public SettingsWindow(App app, bool setup)
    {
        _app = app;
        _setup = setup;
        InitializeComponent();
        var settings = Services.Settings;
        if (setup)
        {
            Title = "Brieftaube – Einrichtung";
            IntroText.Visibility = Visibility.Visible;
            SaveButton.Content = "Fertig – jetzt abgleichen";
        }
        RootBox.Text = Services.ReleaseRoot;
        IntervalBox.Text = settings.IntervalMinutes.ToString(CultureInfo.InvariantCulture);
        AutostartBox.IsChecked = setup || settings.Autostart;
        var state = Services.StateStore.Load();
        ShowRepositories(state.Repositories);
        _userApps = state.Products.Where(product => product.Kind == DeliveryKinds.KnuddelsUserApps)
            .Select(product => new Choice(product.Key, $"{product.ProductName} automatisch freigeben", settings.IsAutoApprove(product.Key))).ToList();
        UserAppList.ItemsSource = _userApps;
        UserAppPanel.Visibility = _userApps.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateSignInState();
    }

    private AppServices Services => _app.Services;

    private void UpdateSignInState()
    {
        var signedIn = Services.Auth.IsSignedIn;
        SignInState.Text = signedIn ? "Angemeldet. Die Anmeldung liegt verschlüsselt in der Windows-Anmeldeinformationsverwaltung dieses Benutzers." : "Nicht angemeldet.";
        SignOutButton.IsEnabled = signedIn;
        LoadButton.IsEnabled = signedIn;
        DeviceButton.IsEnabled = Services.Auth.CanUseDeviceFlow;
        if (!Services.Auth.CanUseDeviceFlow) DeviceHint.Text = "Die Anmeldung per Gerätecode ist in diesem Build nicht eingerichtet (keine Client-ID); bitte ein Fine-grained Token verwenden.";
    }

    private void ShowRepositories(IEnumerable<RepositorySummary> repositories)
    {
        _repositories = repositories
            .Select(repository => new Choice(repository.FullName,
                repository.FullName + (repository.IsPrivate ? " · privat" : string.Empty) + (repository.HasReleases ? string.Empty : " · noch ohne Releases"),
                Services.Settings.IsIncluded(repository.FullName)))
            .ToList();
        RepositoryList.ItemsSource = _repositories;
    }

    private async void OnDeviceSignIn(object sender, RoutedEventArgs e)
    {
        if (_signIn is not null)
        {
            _signIn.Cancel();
            return;
        }
        var flow = Services.Auth.DeviceFlow;
        if (flow is null) return;
        _signIn = new CancellationTokenSource();
        DeviceButton.Content = "Anmeldung abbrechen";
        ErrorText.Text = string.Empty;
        try
        {
            var code = await flow.StartAsync(_signIn.Token);
            System.Windows.Clipboard.SetText(code.UserCode);
            DeviceHint.Text = $"Code {code.UserCode} (in die Zwischenablage kopiert) auf {code.VerificationUri} eingeben und bestätigen. Die Seite wurde im Browser geöffnet.";
            AppServices.OpenUrl(code.VerificationUri);
            var credential = await flow.WaitForTokenAsync(code, _signIn.Token);
            Services.Auth.SaveDeviceCredential(credential);
            DeviceHint.Text = "Anmeldung abgeschlossen.";
            UpdateSignInState();
            await LoadRepositoriesAsync();
        }
        catch (OperationCanceledException)
        {
            DeviceHint.Text = "Anmeldung abgebrochen.";
        }
        catch (DeviceFlowException exception)
        {
            ErrorText.Text = exception.Message;
            DeviceHint.Text = string.Empty;
        }
        finally
        {
            _signIn.Dispose();
            _signIn = null;
            DeviceButton.Content = "Mit GitHub anmelden";
        }
    }

    private async void OnSaveToken(object sender, RoutedEventArgs e)
    {
        try
        {
            Services.Auth.SavePersonalToken(TokenBox.Password);
            TokenBox.Clear();
            ErrorText.Text = string.Empty;
            UpdateSignInState();
            await LoadRepositoriesAsync();
        }
        catch (ArgumentException exception)
        {
            ErrorText.Text = exception.Message;
        }
    }

    private void OnSignOut(object sender, RoutedEventArgs e)
    {
        Services.Auth.SignOut();
        UpdateSignInState();
    }

    private async void OnLoadRepositories(object sender, RoutedEventArgs e) => await LoadRepositoriesAsync();

    private async Task LoadRepositoriesAsync()
    {
        LoadButton.IsEnabled = false;
        ErrorText.Text = "Repositories werden geladen …";
        try
        {
            ShowRepositories(await Services.Engine.RefreshRepositoriesAsync(CancellationToken.None));
            ErrorText.Text = string.Empty;
        }
        catch (GitHubException exception)
        {
            ErrorText.Text = exception.Message;
        }
        finally
        {
            LoadButton.IsEnabled = Services.Auth.IsSignedIn;
        }
    }

    private void OnChooseRoot(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Ablageort wählen", InitialDirectory = Directory.Exists(RootBox.Text) ? RootBox.Text : null };
        if (dialog.ShowDialog(this) == true) RootBox.Text = dialog.FolderName;
    }

    private void OnDefaultRoot(object sender, RoutedEventArgs e) => RootBox.Text = Services.Paths.DefaultReleaseRoot;

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(IntervalBox.Text.Trim(), NumberStyles.None, CultureInfo.CurrentCulture, out var minutes)
            || minutes < Settings.MinimumIntervalMinutes || minutes > Settings.MaximumIntervalMinutes)
        {
            ErrorText.Text = "Der Abstand muss zwischen 5 und 1440 Minuten liegen.";
            return;
        }
        var root = RootBox.Text.Trim();
        if (root.Length == 0 || !Path.IsPathFullyQualified(root))
        {
            ErrorText.Text = "Bitte einen vollständigen Ablageort angeben.";
            return;
        }
        if (_setup && !Services.Auth.IsSignedIn)
        {
            ErrorText.Text = "Bitte zuerst bei GitHub anmelden.";
            return;
        }
        var settings = Services.Settings;
        settings.IntervalMinutes = minutes;
        settings.ReleaseRoot = string.Equals(Path.GetFullPath(root), Services.Paths.DefaultReleaseRoot, StringComparison.OrdinalIgnoreCase) ? null : Path.GetFullPath(root);
        settings.Autostart = AutostartBox.IsChecked == true;
        // Gespeichert wird nur die Abwahl; nicht aufgeführte und künftige Repositories bleiben eingeschlossen.
        var shown = _repositories.Select(choice => choice.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        settings.ExcludedRepositories = [.. settings.ExcludedRepositories.Where(name => !shown.Contains(name)), .. _repositories.Where(choice => !choice.Included).Select(choice => choice.Key)];
        var listed = _userApps.Select(choice => choice.Key).ToHashSet(StringComparer.Ordinal);
        settings.AutoApproveProducts = [.. settings.AutoApproveProducts.Where(key => !listed.Contains(key)), .. _userApps.Where(choice => choice.Included).Select(choice => choice.Key)];
        if (_setup) settings.SetupCompleted = true;
        try
        {
            Services.SaveSettings();
        }
        catch (IOException exception)
        {
            ErrorText.Text = "Einstellungen konnten nicht gespeichert werden: " + exception.Message;
            return;
        }
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        _signIn?.Cancel();
        DialogResult = false;
    }

    protected override void OnClosed(EventArgs e)
    {
        _signIn?.Cancel();
        base.OnClosed(e);
    }
}
