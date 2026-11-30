using System.Windows;
using System.Windows.Controls;
using AblageLotse.Core;

namespace AblageLotse.App;

internal sealed class DeleteCollectionWindow : Window
{
    internal Button CancelButton { get; }
    internal Button ConfirmButton { get; }
    public DeleteCollectionWindow(ArchiveRepository.AreaDeletion plan)
    {
        Style = (Style)Application.Current.FindResource(typeof(Window));
        Title = "Ablage löschen"; Width = 570; SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new StackPanel { Margin = new Thickness(24) };
        root.Children.Add(new TextBlock { Text = $"„{plan.Area}“ in den Papierkorb verschieben?", FontSize = 20, TextWrapping = TextWrapping.Wrap });
        root.Children.Add(new TextBlock { Text = $"Die gesamte Ablage mit {plan.FileCount:N0} Dateien und {plan.FolderCount:N0} Unterordnern wird entfernt.\n\nÜber „Gelöschte Ablagen …“ kannst du sie direkt hier wiederherstellen. Ist der Windows-Papierkorb nicht verfügbar, wird abgebrochen.\n\nGemerkte Zuordnungen zu dieser Ablage werden deaktiviert. Die Änderung wird erst mit „Abgleichen“ übertragen.", TextWrapping = TextWrapping.Wrap, FontSize = 15, Margin = new Thickness(0, 16, 0, 0) });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
        CancelButton = new Button { Content = "Abbrechen", IsCancel = true, IsDefault = true };
        ConfirmButton = new Button { Content = "In Papierkorb verschieben", Style = (Style)Application.Current.FindResource("PrimaryButton") };
        CancelButton.Click += (_, _) => DialogResult = false;
        ConfirmButton.Click += (_, _) => DialogResult = true;
        buttons.Children.Add(CancelButton); buttons.Children.Add(ConfirmButton); root.Children.Add(buttons); Content = root;
    }
}
