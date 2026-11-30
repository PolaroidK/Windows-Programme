using System.Windows;
using System.Windows.Input;
using System.Windows.Shell;

namespace AblageLotse.App;

public static class WindowFrame
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached("Enabled", typeof(bool), typeof(WindowFrame), new PropertyMetadata(false, Configure));
    public static readonly DependencyProperty ActionsProperty = DependencyProperty.RegisterAttached("Actions", typeof(UIElement), typeof(WindowFrame));
    public static readonly RoutedCommand ToggleMaximizeCommand = new();
    public static void SetEnabled(DependencyObject target, bool value) => target.SetValue(EnabledProperty, value);
    public static bool GetEnabled(DependencyObject target) => (bool)target.GetValue(EnabledProperty);
    public static void SetActions(DependencyObject target, UIElement value) => target.SetValue(ActionsProperty, value);
    public static UIElement? GetActions(DependencyObject target) => (UIElement?)target.GetValue(ActionsProperty);

    private static void Configure(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not Window window || args.NewValue is not true) return;
        WindowChrome.SetWindowChrome(window, new WindowChrome { CaptionHeight = 52, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
        window.CommandBindings.Add(new CommandBinding(SystemCommands.CloseWindowCommand, (_, _) => SystemCommands.CloseWindow(window)));
        window.CommandBindings.Add(new CommandBinding(SystemCommands.MinimizeWindowCommand, (_, _) => SystemCommands.MinimizeWindow(window), (_, e) => e.CanExecute = window.ResizeMode != ResizeMode.NoResize));
        window.CommandBindings.Add(new CommandBinding(ToggleMaximizeCommand, (_, _) =>
        {
            if (window.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(window); else SystemCommands.MaximizeWindow(window);
        }, (_, e) => e.CanExecute = window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip));
    }
}
