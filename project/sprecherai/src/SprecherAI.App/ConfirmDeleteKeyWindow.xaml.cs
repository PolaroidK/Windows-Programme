using System.Windows;
using System.Windows.Input;

namespace SprecherAI.App;

public partial class ConfirmDeleteKeyWindow : Window
{
    public ConfirmDeleteKeyWindow() => InitializeComponent();

    private void TitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void CancelClicked(object sender, RoutedEventArgs e) => DialogResult = false;

    private void ConfirmClicked(object sender, RoutedEventArgs e) => DialogResult = true;
}
