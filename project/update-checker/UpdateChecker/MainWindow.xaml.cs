using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using UpdateChecker.Models;
using UpdateChecker.Services;

namespace UpdateChecker;

public partial class MainWindow : Window
{
    private void Minimize_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void Maximize_Click(object sender, RoutedEventArgs e) { if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this); else SystemCommands.MaximizeWindow(this); }
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private readonly SettingsService _settingsService;
    private readonly SolvexService _solvexService;
    private readonly ComparisonService _comparisonService;
    private readonly ObservableCollection<UpdateEntry> _entries = [];
    private readonly ICollectionView _view;
    private readonly DispatcherTimer _autoTimer = new() { Interval = TimeSpan.FromHours(6) };
    private AppSettings _settings;
    private bool _busy;

    public MainWindow() : this(new SettingsService(), null, new ComparisonService()) { }

    internal MainWindow(SettingsService settings, SolvexService? solvex, ComparisonService comparison)
    {
        InitializeComponent();
        foreach (var column in ResultsGrid.Columns)
        {
            column.MinWidth = TableLayout.HeaderWidth(column.Header?.ToString() ?? "", FontFamily, 13);
            column.Width = column.Header?.ToString() switch
            {
                "Anwendung" => new System.Windows.Controls.DataGridLength(3, System.Windows.Controls.DataGridLengthUnitType.Star),
                "Hinweis" => new System.Windows.Controls.DataGridLength(2, System.Windows.Controls.DataGridLengthUnitType.Star),
                _ => new System.Windows.Controls.DataGridLength(column.MinWidth)
            };
            if (column.Header?.ToString() == "Anwendung") column.MinWidth = Math.Max(110, column.MinWidth);
            if (column.Header?.ToString() == "Hinweis") column.MinWidth = Math.Max(80, column.MinWidth);
        }
        var order = new[] { "Anwendung", "Plattform", "Vorhanden", "Verfügbar", "Status", "Hinweis", "Variante" };
        for (var i = 0; i < order.Length; i++)
            ResultsGrid.Columns.First(column => column.Header?.ToString() == order[i]).DisplayIndex = i;
        _settingsService = settings;
        _comparisonService = comparison;
        _settings = _settingsService.Load();
        _solvexService = solvex ?? new SolvexService(_settingsService);
        _view = CollectionViewSource.GetDefaultView(_entries);
        _view.Filter = FilterEntry;
        ResultsGrid.ItemsSource = _view;
        LoadSettingsIntoForm();
        LoginStateText.Text = string.IsNullOrWhiteSpace(_settingsService.LoadRefreshToken()) ? "Nicht verbunden" : "Anmeldung gespeichert";
        _autoTimer.Tick += (_, _) => RunCheck_Click(this, new RoutedEventArgs());
        Loaded += (_, _) =>
        {
            if (_settings.AutoCheck)
            {
                _autoTimer.Start();
                if (Directory.Exists(_settings.AndroidFolder) || !string.IsNullOrWhiteSpace(_settingsService.LoadRefreshToken()))
                    RunCheck_Click(this, new RoutedEventArgs());
            }
        };
        Closed += (_, _) => _autoTimer.Stop();
        UpdateNavigation(false);
    }

    private void LoadSettingsIntoForm()
    {
        AndroidFolderBox.Text = _settings.AndroidFolder;
        EmailBox.Text = _settings.SolvexEmail;
        PublisherIdFilterBox.Text = _settings.PublisherIdFilter;
        RememberLoginBox.IsChecked = _settings.RememberLogin;
        AutoCheckBox.IsChecked = _settings.AutoCheck;
    }

    private void ReadSettingsFromForm()
    {
        _settings.AndroidFolder = AndroidFolderBox.Text.Trim();
        _settings.SolvexEmail = EmailBox.Text.Trim();
        _settings.PublisherIdFilter = PublisherIdFilterBox.Text.Trim();
        _settings.RememberLogin = RememberLoginBox.IsChecked == true;
        _settings.AutoCheck = AutoCheckBox.IsChecked == true;
        _settingsService.Save(_settings);
        _solvexService.SetRememberLogin(_settings.RememberLogin);
        if (_settings.AutoCheck) _autoTimer.Start(); else _autoTimer.Stop();
    }

    private async void RunCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        RunButton.IsEnabled = false;
        RunButton.Content = "Abgleich läuft …";
        InfoText.Text = "Windows-Apps werden mit Solvex abgeglichen; Android-Pakete liest UpdateChecker aus deinem Ordner.";
        _entries.Clear();
        var errors = new List<string>();
        try
        {
            ReadSettingsFromForm();
            if (!string.IsNullOrWhiteSpace(_settings.AndroidFolder) && !Directory.Exists(_settings.AndroidFolder))
                errors.Add("Android-Ordner nicht gefunden.");
            try
            {
                var windowsApps = await _solvexService.GetWindowsAppsAsync();
                foreach (var row in await Task.Run(() => _comparisonService.CompareWindows(windowsApps, _settings.PublisherIdFilter))) _entries.Add(row);
            }
            catch (Exception ex) { errors.Add("Windows / Solvex: " + ex.Message); }
            if (Directory.Exists(_settings.AndroidFolder))
            {
                try
                {
                    var apps = await _solvexService.GetAppsAsync();
                    foreach (var row in await Task.Run(() => _comparisonService.CompareAndroid(_settings.AndroidFolder, apps, _settings.PublisherIdFilter))) _entries.Add(row);
                }
                catch (Exception ex) { errors.Add("Android / Solvex: " + ex.Message); }
            }
            UpdateSummary();
            var now = DateTime.Now;
            LastRunText.Text = "Zuletzt geprüft · " + now.ToString("dd.MM.yyyy · HH:mm");
            var updates = _entries.Count(x => x.Status == "Update verfügbar");
            MonitorState.Text = errors.Count > 0 ? "Abgleich unvollständig" : updates == 0 ? "Alles im Blick" : $"{updates} Update{(updates == 1 ? "" : "s")} gefunden";
            InfoText.Text = errors.Count > 0 ? string.Join("  ·  ", errors) : "";
        }
        catch (Exception ex)
        {
            InfoText.Text = ex.Message;
        }
        finally
        {
            _busy = false;
            RunButton.IsEnabled = true;
            RunButton.Content = "⟳   Jetzt abgleichen";
        }
    }

    private void UpdateSummary()
    {
        ResultsGrid.Columns.First(column => column.Header?.ToString() == "Status").Width =
            new System.Windows.Controls.DataGridLength(TableLayout.StatusWidth(_entries.Select(entry => entry.Status), FontFamily, 13));
        TotalCount.Text = _entries.Count.ToString();
        UpdateCount.Text = _entries.Count(x => x.Status == "Update verfügbar").ToString();
        WindowsCount.Text = _entries.Count(x => x.Platform == "Windows").ToString();
        AndroidCount.Text = _entries.Count(x => x.Platform == "Android").ToString();
        _view.Refresh();
        UpdateResultCount();
    }

    private bool FilterEntry(object item)
    {
        if (item is not UpdateEntry entry) return false;
        var platform = (PlatformFilter.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString();
        var status = (StatusFilter.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString();
        var search = SearchBox?.Text?.Trim();
        return EntryFilter.Matches(entry, platform, status, search);
    }

    private void FilterChanged(object sender, EventArgs e)
    {
        if (_view is not null) { _view.Refresh(); UpdateResultCount(); UpdateNavigation(SettingsPage.Visibility == Visibility.Visible); }
    }
    private void UpdateResultCount()
    {
        var count = _view.Cast<UpdateEntry>().Count();
        ResultsSubtitle.Text = count == 1 ? "1 Ergebnis" : $"{count} Ergebnisse";
    }
    private void Overview_Click(object sender, RoutedEventArgs e) { SettingsPage.Visibility = Visibility.Collapsed; DashboardPage.Visibility = Visibility.Visible; UpdateNavigation(false); }
    private void Settings_Click(object sender, RoutedEventArgs e) { DashboardPage.Visibility = Visibility.Collapsed; SettingsPage.Visibility = Visibility.Visible; UpdateNavigation(true); }
    private void UpdateNavigation(bool settings)
    {
        var platform = (PlatformFilter.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString();
        void Mark(System.Windows.Controls.Button button, bool active) => button.Background = active ? (System.Windows.Media.Brush)FindResource("SelectedBrush") : System.Windows.Media.Brushes.Transparent;
        Mark(OverviewNav, !settings && platform is not ("Windows" or "Android"));
        Mark(WindowsNav, !settings && platform == "Windows");
        Mark(AndroidNav, !settings && platform == "Android");
        Mark(SettingsNav, settings);
    }
    private void PlatformWindows_Click(object sender, RoutedEventArgs e) { Overview_Click(sender, e); PlatformFilter.SelectedIndex = 1; }
    private void PlatformAndroid_Click(object sender, RoutedEventArgs e) { Overview_Click(sender, e); PlatformFilter.SelectedIndex = 2; }

    private void BrowseAndroid_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Views.FolderPickerWindow("Android-Ordner auswählen", AndroidFolderBox.Text) { Owner = this };
        if (dialog.ShowDialog() == true) AndroidFolderBox.Text = dialog.SelectedPath;
    }

    private async void Login_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(EmailBox.Text) || string.IsNullOrWhiteSpace(PasswordBox.Password))
        {
            Views.NotificationWindow.Present(this, "Solvex-Anmeldung", "Bitte gib deine Solvex-E-Mail-Adresse und dein Passwort ein.");
            return;
        }
        LoginButton.IsEnabled = false;
        LoginButton.Content = "Anmeldung läuft …";
        try
        {
            ReadSettingsFromForm();
            await _solvexService.SignInAsync(EmailBox.Text.Trim(), PasswordBox.Password, _settings.RememberLogin);
            PasswordBox.Clear();
            LoginStateText.Text = _settings.RememberLogin ? "Verbunden · Anmeldung verschlüsselt gespeichert" : "Angemeldet · nur für diese Sitzung";
            InfoText.Text = "";
            Views.NotificationWindow.Present(this, "UpdateChecker", "Die Anmeldung bei Solvex war erfolgreich.");
        }
        catch (Exception ex) { Views.NotificationWindow.Present(this, "Solvex-Anmeldung fehlgeschlagen", ex.Message); }
        finally { PasswordBox.Clear(); LoginButton.IsEnabled = true; LoginButton.Content = "Bei Solvex anmelden"; }
    }

    private void Logout_Click(object sender, RoutedEventArgs e)
    {
        _solvexService.SignOut();
        PasswordBox.Clear();
        LoginStateText.Text = "Nicht verbunden";
        InfoText.Text = "";
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        ReadSettingsFromForm();
        InfoText.Text = "";
        Views.NotificationWindow.Present(this, "UpdateChecker", "Deine Einstellungen wurden gespeichert.");
    }
}
