using System.Globalization;
using System.Windows;

namespace MDReadEdit;

public partial class TableDialog : Window
{
    public bool IsDarkTheme { get; set; }
    public int ColumnCount { get; private set; } = 2;
    public int RowCount { get; private set; } = 2;

    public TableDialog()
    {
        InitializeComponent();
        Loaded += (_, _) => ColumnsTextBox.Focus();
    }

    private void Window_SourceInitialized(object? sender, EventArgs e) => MainWindow.ApplyWindowChromeTheme(this, IsDarkTheme);

    private void InsertButton_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(ColumnsTextBox.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var columns) || columns is < 1 or > 20)
        {
            ShowValidation("Gib eine Spaltenanzahl zwischen 1 und 20 ein.", ColumnsTextBox);
            return;
        }

        if (!int.TryParse(RowsTextBox.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var rows) || rows is < 1 or > 100)
        {
            ShowValidation("Gib eine Datenzeilenanzahl zwischen 1 und 100 ein.", RowsTextBox);
            return;
        }

        ColumnCount = columns;
        RowCount = rows;
        DialogResult = true;
    }

    private void ShowValidation(string message, System.Windows.Controls.TextBox input)
    {
        ValidationText.Text = message;
        ValidationText.Visibility = Visibility.Visible;
        input.Focus();
        input.SelectAll();
    }
}
