using System.Windows;

namespace AblageLotse.App;

public partial class App : Application
{
    /// <summary>Technische Kennung im Kennungsraum de.solvex.&lt;name&gt;; benennt den Profilordner.</summary>
    public const string Identity = "de.solvex.ablagelotse";

    protected override void OnExit(ExitEventArgs e) { PreviewWorker.Shutdown(); base.OnExit(e); }

    // Profil unter %LOCALAPPDATA%\de.solvex.ablagelotse; ein Profil unter dem bisherigen Namen „AblageLotse“ wird übernommen.
    private static string DefaultProfile()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return AblageLotse.Core.LegacyDataMigration.Migrate(Path.Combine(local, "AblageLotse"), Path.Combine(local, Identity));
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            AppMessage.Show("Ein Vorgang konnte nicht abgeschlossen werden. Bitte den Dateibestand neu laden und den Vorgang erneut versuchen. Vorhandene Dateien bleiben erhalten.", "AblageLotse");
            args.Handled = true;
        };
        string? Arg(string flag) { var index = Array.IndexOf(e.Args, flag); return index >= 0 && index + 1 < e.Args.Length ? e.Args[index + 1] : null; }
        var profile = Arg("--profile"); var repository = Arg("--repo");
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        if (Arg("--self-check") is { } result)
        {
            // Nie mit dem persönlichen Profil: beide Pfade müssen ausdrücklich angegeben sein.
            if (profile == null || repository == null) { Shutdown(2); return; }
            Shutdown(await SelfCheck.RunAsync(new MainWindow(profile, repository, "light"), result));
            return;
        }
        var window = new MainWindow(profile ?? DefaultProfile(), repository, Arg("--theme"));
        MainWindow = window;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        window.Show();
        await window.InitializeAsync();
    }
}
