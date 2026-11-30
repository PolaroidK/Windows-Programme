namespace UpdateChecker;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);
        if (MainWindow is null)
        {
            MainWindow = new MainWindow();
            MainWindow.Show();
        }
    }
}
