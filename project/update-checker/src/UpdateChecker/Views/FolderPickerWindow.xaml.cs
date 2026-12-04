using System.IO;
using System.Windows;
using System.Windows.Input;

namespace UpdateChecker.Views;

public partial class FolderPickerWindow : Window
{
    private string _current = "";
    private string[] _children = [];
    public string SelectedPath { get; private set; } = "";
    public FolderPickerWindow(string title, string initialPath)
    {
        InitializeComponent(); Title = title; Caption.Text = title;
        Navigate(Directory.Exists(initialPath) ? initialPath : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
    }
    private void Navigate(string path)
    {
        try
        {
            var full = Path.GetFullPath(path.Trim());
            if (!Directory.Exists(full)) throw new DirectoryNotFoundException();
            var folders = Directory.GetDirectories(full).OrderBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase).ToArray();
            _current = full; _children = folders; PathBox.Text = full;
            Folders.ItemsSource = folders.Select(Path.GetFileName).ToArray(); Status.Text = "";
        }
        catch (UnauthorizedAccessException) { Status.Text = "Auf diesen Ordner hast du keinen Zugriff."; }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException) { Status.Text = "Dieser Ordner ist nicht verfügbar."; }
    }
    private void Up_Click(object sender, RoutedEventArgs e) { if (Directory.GetParent(_current) is { } parent) Navigate(parent.FullName); }
    private void OpenPath_Click(object sender, RoutedEventArgs e) => Navigate(PathBox.Text);
    private void Path_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { Navigate(PathBox.Text); e.Handled = true; } }
    private void Folder_DoubleClick(object sender, MouseButtonEventArgs e) { if (Folders.SelectedIndex is var index && index >= 0 && index < _children.Length) Navigate(_children[index]); }
    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();
    private void Select_Click(object sender, RoutedEventArgs e)
    {
        Navigate(PathBox.Text);
        if (!string.IsNullOrEmpty(Status.Text)) return;
        SelectedPath = _current; DialogResult = true;
    }
}
