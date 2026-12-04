using System.Windows;

namespace UpdateChecker.Views;

public partial class NotificationWindow : Window
{
    public NotificationWindow(string title, string message)
    {
        InitializeComponent(); Title = title; Caption.Text = title; Message.Text = message;
    }
    private void Dismiss_Click(object sender, RoutedEventArgs e) => Close();
    public static void Present(Window owner, string title, string message) => new NotificationWindow(title, message) { Owner = owner }.ShowDialog();
}
