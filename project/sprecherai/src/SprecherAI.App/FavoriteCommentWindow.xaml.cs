using System.Windows;

namespace SprecherAI.App;

public partial class FavoriteCommentWindow : Window
{
    public FavoriteCommentWindow(string comment)
    {
        InitializeComponent();
        CommentBox.Text = comment;
        Loaded += (_, _) => { CommentBox.Focus(); CommentBox.CaretIndex = CommentBox.Text.Length; };
    }
    public string Comment => CommentBox.Text;
    private void SaveClicked(object sender, RoutedEventArgs e) => DialogResult = true;
}
