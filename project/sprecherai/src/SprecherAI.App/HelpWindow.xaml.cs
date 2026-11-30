using System.Windows;
using System.Windows.Input;

namespace SprecherAI.App;

public partial class HelpWindow : Window
{
    public HelpWindow() => InitializeComponent();

    private void TitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void CloseClicked(object sender, RoutedEventArgs e) => Close();
}
