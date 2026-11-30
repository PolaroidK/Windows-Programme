using System.Windows;
using System.Windows.Threading;
using AblageLotse.App;

namespace AblageLotse.UiTests;

/// <summary>Startet die echte Oberfläche unsichtbar mit synthetischem Archiv und Profil.</summary>
internal sealed class Program : Application
{
    [STAThread]
    private static int Main()
    {
        var app = new Program();
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/AblageLotse.App;component/Theme.xaml", UriKind.Relative) });
        return app.Run();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        // Ein Dialog würde die unsichtbare Prüfung aufhalten und gilt deshalb als Fehler.
        AppMessage.Interceptor = (message, title) => throw new InvalidOperationException("Unerwarteter Dialog im isolierten Test: " + title + " · " + message);
        string? Arg(string flag) { var index = Array.IndexOf(e.Args, flag); return index >= 0 && index + 1 < e.Args.Length ? e.Args[index + 1] : null; }
        string Need(string flag) => Arg(flag) ?? throw new InvalidOperationException("Argument fehlt: " + flag);
        var image = Arg("--capture") ?? "ui-test"; MainWindow? window = null; int exit = 1;
        try
        {
            string repository = Need("--repo"), profile = Need("--profile");
            if (!File.Exists(Path.Combine(repository, ".ablagelotse-ui-fixture")) || !File.Exists(Path.Combine(profile, ".ablagelotse-ui-profile")))
                throw new InvalidOperationException("Prüfungen sind ausschließlich für ausdrücklich markierte synthetische Testarchive und Testprofile freigegeben.");
            window = new MainWindow(profile, repository, Arg("--theme")); MainWindow = window;
            await window.InitializeAsync();
            await (window.Session ?? throw new InvalidOperationException("Testarchiv nicht verbunden.")).IndexTask;
            if (e.Args.Contains("--ui-test"))
            {
                await new GeneralTests(window).RunAsync();
                await new FileActionTests(window).RunAsync();
                await new InboxTests(window).RunAsync();
                await new DragDropTests(window).RunAsync();
                await new NavigationTests(window).RunAsync();
            }
            var checks = new LayoutChecks(window);
            checks.Show(Arg("--folder") ?? "", Arg("--select"));
            bool compact = Arg("--compact") == "true"; int width = compact ? 980 : 1360, height = compact ? 650 : 900;
            checks.ShowBusy(Arg("--busy") == "true");
            var content = Rendering.Prepare(window, width, height);
            checks.ShowDropTarget(Arg("--drop-target"));
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            // Die eingebettete Vorschau lädt bewusst verzögert.
            if (Arg("--select") != null) { await Task.Delay(800); content.UpdateLayout(); }
            checks.CheckLayout();
            if (window.IsVisible) throw new InvalidOperationException("Aufnahmefenster darf nicht sichtbar sein.");
            Rendering.Save(content, width, height, image);
            if (e.Args.Contains("--ui-test")) File.WriteAllText(image + ".checks.txt", "OK");
            exit = 0;
        }
        catch (Exception ex) { File.WriteAllText(image + ".error.txt", ex.ToString()); }
        window?.DisposeServices();
        PreviewWorker.Shutdown();
        Shutdown(exit);
    }
}
