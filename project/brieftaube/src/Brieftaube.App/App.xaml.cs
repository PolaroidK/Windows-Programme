using System.Windows;
using Brieftaube.App.Views;
using Brieftaube.Core.Platform;
using Brieftaube.Core.Storage;
using Brieftaube.Core.Sync;
using Forms = System.Windows.Forms;

namespace Brieftaube.App;

/// <summary>
/// Programm im Infobereich: eine Instanz je Benutzer, Abgleich beim Start und im eingestellten Abstand,
/// Benachrichtigungen bei neuen Releases und Fehlern. Schließen des Fensters beendet das Programm nicht.
/// </summary>
public partial class App : System.Windows.Application
{
    private const string InstanceName = AppIdentity.Id;
    private Mutex? _instance;
    private EventWaitHandle? _activate;
    private Forms.NotifyIcon? _tray;
    private Views.MainWindow? _window;
    private readonly SemaphoreSlim _wake = new(0);
    private readonly CancellationTokenSource _stopping = new();
    private bool _syncing;

    public AppServices Services { get; internal set; } = null!;
    public SyncReport? LastReport { get; private set; }
    public event EventHandler? StateChanged;

    public bool IsSyncing => _syncing;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Gleiche AppUserModelID wie die Startmenüverknüpfung: Benachrichtigungen erscheinen unter „Brieftaube“.
        _ = NativeMethods.SetCurrentProcessExplicitAppUserModelID(AppIdentity.Id);
        if (e.Args.Contains(AutostartService.RemoveArgument, StringComparer.OrdinalIgnoreCase))
        {
            new AutostartService(Environment.ProcessPath ?? string.Empty, AppIdentity.Id).Apply(false);
            Shutdown();
            return;
        }
        var scope = Environment.UserName;
        _instance = new Mutex(true, $@"Local\{InstanceName}.{scope}", out var first);
        _activate = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{InstanceName}.{scope}.Zeigen");
        if (!first)
        {
            // Zweiter Start: vorhandene Instanz nach vorn holen und beenden.
            _activate.Set();
            Shutdown();
            return;
        }
        try
        {
            Services = new AppServices();
        }
        catch (SettingsCorruptException exception)
        {
            System.Windows.MessageBox.Show(exception.Message + "\n\nBitte die Datei prüfen oder entfernen; Brieftaube überschreibt sie nicht.", "Brieftaube", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
        DispatcherUnhandledException += (_, args) =>
        {
            Services.Log.Error("Unerwarteter Fehler in der Oberfläche.", args.Exception);
            Notify("Brieftaube", "Unerwarteter Fehler: " + args.Exception.Message, Forms.ToolTipIcon.Error);
            args.Handled = true;
        };
        SessionEnding += (_, _) => Quit();
        CreateTray();
        _ = Task.Run(WaitForActivationAsync);

        var hidden = e.Args.Contains(AutostartService.AutostartArgument, StringComparer.OrdinalIgnoreCase);
        if (!Services.Settings.SetupCompleted)
        {
            ShowSettings(setup: true);
        }
        else
        {
            if (!hidden) ShowMainWindow();
            StartLoop();
        }
    }

    private void CreateTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Öffnen", null, (_, _) => ShowMainWindow());
        menu.Items.Add("Jetzt prüfen", null, (_, _) => CheckNow());
        menu.Items.Add("Ablage öffnen", null, (_, _) => AppServices.OpenFolder(Services.ReleaseRoot));
        menu.Items.Add("Einstellungen", null, (_, _) => ShowSettings(setup: false));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Beenden", null, (_, _) => Quit());
        using var stream = GetResourceStream(new Uri("pack://application:,,,/Assets/Brieftaube.ico"))!.Stream;
        _tray = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(stream),
            Text = "Brieftaube",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.DoubleClick += (_, _) => ShowMainWindow();
        _tray.BalloonTipClicked += (_, _) => ShowMainWindow();
    }

    private async Task WaitForActivationAsync()
    {
        while (!_stopping.IsCancellationRequested && _activate is not null)
        {
            if (WaitHandle.WaitAny([_activate, _stopping.Token.WaitHandle]) != 0) return;
            await Dispatcher.InvokeAsync(ShowMainWindow);
        }
    }

    public void ShowMainWindow()
    {
        _window ??= new Views.MainWindow(this);
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    public void ShowSettings(bool setup)
    {
        var dialog = new SettingsWindow(this, setup);
        if (_window is { IsVisible: true }) dialog.Owner = _window;
        var saved = dialog.ShowDialog() == true;
        if (setup)
        {
            if (!saved || !Services.Settings.SetupCompleted)
            {
                // Ohne abgeschlossene Einrichtung gibt es nichts abzugleichen.
                Quit();
                return;
            }
            ShowMainWindow();
            StartLoop();
            return;
        }
        if (saved) CheckNow();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private bool _loopStarted;

    private void StartLoop()
    {
        if (_loopStarted) return;
        _loopStarted = true;
        _ = LoopAsync();
    }

    public void CheckNow()
    {
        if (!_loopStarted) StartLoop();
        else _wake.Release();
    }

    private async Task LoopAsync()
    {
        while (!_stopping.IsCancellationRequested)
        {
            var delay = Services.Settings.Interval;
            if (Services.Auth.IsSignedIn)
            {
                var report = await RunOnceAsync();
                if (report?.RetryAt is { } retry && retry - DateTimeOffset.Now > delay) delay = retry - DateTimeOffset.Now;
            }
            try
            {
                await _wake.WaitAsync(delay, _stopping.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            while (_wake.CurrentCount > 0) await _wake.WaitAsync(0);
        }
    }

    private async Task<SyncReport?> RunOnceAsync()
    {
        _syncing = true;
        StateChanged?.Invoke(this, EventArgs.Empty);
        try
        {
            var report = await Services.Engine.RunAsync(Services.Settings, _stopping.Token);
            LastReport = report;
            NotifyAbout(report);
            return report;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Services.Log.Error("Abgleich fehlgeschlagen.", exception);
            Notify("Abgleich fehlgeschlagen", exception.Message, Forms.ToolTipIcon.Error);
            return null;
        }
        finally
        {
            _syncing = false;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void NotifyAbout(SyncReport report)
    {
        switch (report.Abort)
        {
            case SyncAbort.SignInRequired:
                Notify("Anmeldung erforderlich", report.Message, Forms.ToolTipIcon.Warning);
                return;
            case SyncAbort.RateLimited:
            case SyncAbort.Offline:
                // Wird beim nächsten Lauf wiederholt; nur im Fenster sichtbar, um nicht bei jedem Netzausfall zu stören.
                return;
        }
        var fresh = report.Products.Where(product => product.Level == StatusLevel.New).ToList();
        if (fresh.Count > 0)
        {
            Notify("Neue Releases abgelegt", string.Join(", ", fresh.Select(product => $"{product.ProductName} {product.LatestVersion}")), Forms.ToolTipIcon.Info);
        }
        var approvals = report.Products.Where(product => product.CanApprove).ToList();
        var errors = report.Products.Where(product => product.Level == StatusLevel.Error).ToList();
        if (errors.Count > 0)
        {
            Notify("Fehler beim Abgleich", string.Join(", ", errors.Select(product => product.ProductName)), Forms.ToolTipIcon.Error);
        }
        else if (approvals.Count > 0 && approvals.Any(product => !_announced.Contains(product.Key + product.LatestVersion)))
        {
            Notify("Freigabe wartet", string.Join(", ", approvals.Select(product => $"{product.ProductName} {product.LatestVersion}")), Forms.ToolTipIcon.Info);
        }
        foreach (var product in approvals) _announced.Add(product.Key + product.LatestVersion);
        if (report.SelfUpdate is not null) Notify("Brieftaube aktualisieren", report.SelfUpdate, Forms.ToolTipIcon.Info);
    }

    private readonly HashSet<string> _announced = new(StringComparer.Ordinal);

    public void Notify(string title, string text, Forms.ToolTipIcon icon)
    {
        if (_tray is null) return;
        Dispatcher.Invoke(() => _tray.ShowBalloonTip(8000, title, text.Length > 240 ? text[..237] + "…" : text, icon));
    }

    public void Quit()
    {
        _stopping.Cancel();
        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.Dispose();
            _tray = null;
        }
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Services?.Dispose();
        _activate?.Dispose();
        if (_instance is not null)
        {
            try { _instance.ReleaseMutex(); } catch (ApplicationException) { }
            _instance.Dispose();
        }
        base.OnExit(e);
    }
}
