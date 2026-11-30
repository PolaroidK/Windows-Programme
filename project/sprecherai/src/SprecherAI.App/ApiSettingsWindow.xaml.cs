using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using SprecherAI.App.ViewModels;

namespace SprecherAI.App;

public partial class ApiSettingsWindow : Window
{
    private readonly MainViewModel viewModel;
    private bool isApiKeyRevealed;

    public ApiSettingsWindow(MainViewModel viewModel)
    {
        this.viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
    }

    private void TitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void CloseClicked(object sender, RoutedEventArgs e) => Close();

    private async void ChooseExportDirectoryClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Exportordner auswählen",
            InitialDirectory = System.IO.Directory.Exists(viewModel.ExportDirectory)
                ? viewModel.ExportDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dialog.ShowDialog(this) == true)
            await viewModel.SetExportDirectoryAsync(dialog.FolderName);
    }

    private async void SaveApiKeyClicked(object sender, RoutedEventArgs e)
    {
        var key = GetApiKeyInput();
        if (string.IsNullOrWhiteSpace(key)) return;
        ClearApiKeyInput();
        await viewModel.SaveApiKeyAsync(key);
    }

    private async void DeleteApiKeyClicked(object sender, RoutedEventArgs e)
    {
        if (!viewModel.ApiKeyConfigured) return;
        var confirmation = new ConfirmDeleteKeyWindow { Owner = this };
        if (confirmation.ShowDialog() != true) return;
        await viewModel.RemoveApiKeyAsync();
        ClearApiKeyInput();
    }

    private void ApiKeyPasswordChanged(object sender, RoutedEventArgs e) => UpdateApiKeyInputState();

    private void ApiKeyTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => UpdateApiKeyInputState();

    private void ToggleApiKeyVisibilityClicked(object sender, RoutedEventArgs e)
    {
        if (isApiKeyRevealed)
        {
            ApiKeyBox.Password = ApiKeyTextBox.Text;
            isApiKeyRevealed = false;
            ApiKeyTextBox.Visibility = Visibility.Collapsed;
            ApiKeyBox.Visibility = Visibility.Visible;
            ApiKeyVisibilityButton.Content = "Anzeigen";
            ApiKeyBox.Focus();
        }
        else
        {
            ApiKeyTextBox.Text = ApiKeyBox.Password;
            isApiKeyRevealed = true;
            ApiKeyBox.Visibility = Visibility.Collapsed;
            ApiKeyTextBox.Visibility = Visibility.Visible;
            ApiKeyVisibilityButton.Content = "Verbergen";
            ApiKeyTextBox.CaretIndex = ApiKeyTextBox.Text.Length;
            ApiKeyTextBox.Focus();
        }
        UpdateApiKeyInputState();
    }

    private string GetApiKeyInput() => isApiKeyRevealed ? ApiKeyTextBox.Text : ApiKeyBox.Password;

    private void ClearApiKeyInput()
    {
        ApiKeyTextBox.Clear();
        ApiKeyBox.Clear();
        isApiKeyRevealed = false;
        ApiKeyTextBox.Visibility = Visibility.Collapsed;
        ApiKeyBox.Visibility = Visibility.Visible;
        ApiKeyVisibilityButton.Content = "Anzeigen";
        UpdateApiKeyInputState();
    }

    private void UpdateApiKeyInputState()
    {
        var hasInput = !string.IsNullOrWhiteSpace(GetApiKeyInput());
        SaveApiKeyButton.IsEnabled = hasInput;
        ApiKeyPlaceholder.Visibility = hasInput ? Visibility.Collapsed : Visibility.Visible;
        ApiKeyVisibilityButton.IsEnabled = hasInput;
    }
}
