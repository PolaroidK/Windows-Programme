using System.Windows;

namespace MDReadEdit;

public partial class App : Application
{
    internal static bool SuppressInteractiveStartup { get; set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (SuppressInteractiveStartup) return;

        var window = new MainWindow();
        MainWindow = window;
        window.Show();

        if (e.Args.Length > 0)
            window.OpenFile(e.Args[0]);
    }
}
