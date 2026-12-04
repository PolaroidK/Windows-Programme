using System.Windows;
using System.Windows.Threading;
using AblageLotse.App;

namespace AblageLotse.UiTests;

/// <summary>
/// Eine einzige WPF-Anwendung auf einem eigenen STA-Thread für alle Oberflächentests.
/// Fenster werden nie angezeigt; ein Dialog gilt im isolierten Test als Fehler.
/// </summary>
internal static class WpfHost
{
    private static readonly Lazy<Dispatcher> dispatcher = new(Start);

    public static Task RunAsync(Func<Task> action) => dispatcher.Value.InvokeAsync(action).Task.Unwrap();

    private static Dispatcher Start()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            try
            {
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/AblageLotse.App;component/Theme.xaml", UriKind.Relative) });
                AppMessage.Interceptor = (message, title) => throw new InvalidOperationException("Unerwarteter Dialog im isolierten Test: " + title + " · " + message);
                ready.SetResult(Dispatcher.CurrentDispatcher);
            }
            catch (Exception ex) { ready.SetException(ex); return; }
            Dispatcher.Run();
        }) { IsBackground = true, Name = "WPF-Testhost" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => PreviewWorker.Shutdown();
        return ready.Task.GetAwaiter().GetResult();
    }

    /// <summary>Öffnet das echte Hauptfenster unsichtbar mit neuem synthetischem Archiv und Profil, führt die Prüfung aus und gibt es wieder frei.</summary>
    public static Task WithWindowAsync(string theme, Func<MainWindow, Task> test) => RunAsync(async () =>
    {
        var (repository, profile) = Testarchiv.Create();
        var window = new MainWindow(profile, repository, theme); Application.Current.MainWindow = window;
        try
        {
            await window.InitializeAsync();
            await (window.Session ?? throw new InvalidOperationException("Testarchiv nicht verbunden.")).IndexTask;
            await test(window);
            if (window.IsVisible) throw new InvalidOperationException("Das Testfenster darf nicht sichtbar sein.");
        }
        finally { window.DisposeServices(); window.Close(); }
    });
}
