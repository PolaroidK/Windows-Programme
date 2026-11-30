using System.Windows;
using System.Windows.Controls;

namespace AblageLotse.App;

internal sealed class MessageWindow : Window
{
    public MessageBoxResult Result { get; private set; } = MessageBoxResult.Cancel;
    public MessageWindow(string message, string title, MessageBoxButton buttons)
    {
        Style = (Style)Application.Current.FindResource(typeof(Window));
        Title = title; Width = 540; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new StackPanel { Margin = new Thickness(24) };
        root.Children.Add(new ScrollViewer { Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 16 }, MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) }; root.Children.Add(actions);
        void Add(string text, MessageBoxResult result, bool primary, bool cancel)
        {
            var button = new Button { Content = text, IsDefault = primary, IsCancel = cancel };
            if (primary) button.Style = (Style)Application.Current.FindResource("PrimaryButton");
            button.Click += (_, _) => { Result = result; DialogResult = primary; }; actions.Children.Add(button);
        }
        if (buttons == MessageBoxButton.YesNo) { Add("Nein", MessageBoxResult.No, false, true); Add("Ja", MessageBoxResult.Yes, true, false); }
        else if (buttons == MessageBoxButton.YesNoCancel) { Add("Abbrechen", MessageBoxResult.Cancel, false, true); Add("Nicht speichern", MessageBoxResult.No, false, false); Add("Speichern", MessageBoxResult.Yes, true, false); }
        else if (buttons == MessageBoxButton.OKCancel) { Add("Abbrechen", MessageBoxResult.Cancel, false, true); Add("OK", MessageBoxResult.OK, true, false); }
        else Add("OK", MessageBoxResult.OK, true, true);
        Content = root;
    }
}

internal static class AppMessage
{
    /// <summary>Ersetzt den Dialog, etwa wenn kein Fenster erscheinen darf.</summary>
    internal static Func<string, string, MessageBoxResult>? Interceptor { get; set; }
    public static MessageBoxResult Show(string message, string title) => Show(Application.Current.MainWindow, message, title);
    public static MessageBoxResult Show(Window? owner, string message, string title, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.None)
    {
        if (Interceptor != null) return Interceptor(message, title);
        var window = new MessageWindow(message, title, buttons);
        if (owner?.IsVisible == true) window.Owner = owner;
        window.ShowDialog(); return window.Result;
    }
}
