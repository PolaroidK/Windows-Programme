using System.ComponentModel;
using System.Windows;
using Brieftaube.Core.Sync;

namespace Brieftaube.App.Views;

/// <summary>Produktliste mit abgelegter und neuester Version, Status und Hinweisen; Schließen blendet nur aus.</summary>
public partial class MainWindow : Window
{
    private readonly App _app;

    public MainWindow(App app)
    {
        _app = app;
        InitializeComponent();
        _app.StateChanged += (_, _) => Refresh();
        Refresh();
    }

    private void Refresh()
    {
        var services = _app.Services;
        var state = services.StateStore.Load();
        var selected = (Products.SelectedItem as ProductStatus)?.Key;
        Products.ItemsSource = state.Products;
        if (selected is not null) Products.SelectedItem = state.Products.FirstOrDefault(product => product.Key == selected);
        AccountText.Text = services.Auth.IsSignedIn
            ? $"Angemeldet{(state.Account is null ? string.Empty : " als " + state.Account)} · Version {services.Version}"
            : "Nicht angemeldet – bitte in den Einstellungen anmelden";
        RootText.Text = "Ablage: " + services.ReleaseRoot;
        RunText.Text = _app.IsSyncing
            ? "Abgleich läuft …"
            : state.LastRun is { } last ? $"Letzte Prüfung {last.ToLocalTime():dd.MM.yyyy HH:mm}: {state.LastRunMessage}" : "Noch nicht geprüft.";
        CheckButton.IsEnabled = !_app.IsSyncing;
        OnSelectionChanged(this, null!);
    }

    private void OnSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        var product = Products.SelectedItem as ProductStatus;
        ApproveButton.IsEnabled = product is { CanApprove: true } && !_app.IsSyncing;
        FolderButton.IsEnabled = product?.Folder is not null;
        DetailText.Text = product is null ? string.Empty : product.HasHints ? product.HintText : product.LatestTag is null ? string.Empty : $"Tag {product.LatestTag}";
    }

    private void OnCheck(object sender, RoutedEventArgs e) => _app.CheckNow();

    private void OnOpenRoot(object sender, RoutedEventArgs e) => AppServices.OpenFolder(_app.Services.ReleaseRoot);

    private void OnSettings(object sender, RoutedEventArgs e) => _app.ShowSettings(setup: false);

    private void OnOpenProduct(object sender, RoutedEventArgs e)
    {
        if (Products.SelectedItem is ProductStatus { Folder: { } folder }) AppServices.OpenFolder(folder);
    }

    private async void OnApprove(object sender, RoutedEventArgs e)
    {
        if (Products.SelectedItem is not ProductStatus { CanApprove: true } product) return;
        var answer = System.Windows.MessageBox.Show(this,
            $"{product.ProductName} {product.LatestVersion} freigeben?\n\nUploadordner und Freigabe werden in die Ablage geschrieben; MyChannel Deploy lädt die App danach automatisch hoch.",
            "Freigeben", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (answer != MessageBoxResult.OK) return;
        ApproveButton.IsEnabled = false;
        try
        {
            var result = await _app.Services.Engine.ApproveAsync(_app.Services.Settings, product.Key, CancellationToken.None);
            _app.Notify("Freigegeben", $"{result.ProductName} {result.LatestVersion}", System.Windows.Forms.ToolTipIcon.Info);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or Core.Delivery.UserAppPackageException)
        {
            _app.Services.Log.Error($"Freigabe von {product.Key} fehlgeschlagen.", exception);
            System.Windows.MessageBox.Show(this, exception.Message, "Freigabe fehlgeschlagen", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        Refresh();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Das Programm läuft im Infobereich weiter; Beenden über dessen Menü.
        e.Cancel = true;
        Hide();
        base.OnClosing(e);
    }
}
