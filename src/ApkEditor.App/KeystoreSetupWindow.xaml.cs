using System.Windows;

namespace ApkEditor.App;

public partial class KeystoreSetupWindow : Window
{
    private readonly ViewModels.SettingsViewModel _prefs;

    public KeystoreSetupWindow(ViewModels.SettingsViewModel prefs)
    {
        InitializeComponent();
        _prefs = prefs;
        DataContext = prefs;
    }

    private async void OnContinueClick(object sender, RoutedEventArgs e)
    {
        await CheckAndFinishAsync((FrameworkElement)sender, true);
    }

    private async void OnCheckClick(object sender, RoutedEventArgs e)
    {
        await CheckAndFinishAsync((FrameworkElement)sender, false);
    }

    private async Task CheckAndFinishAsync(FrameworkElement button, bool closeWhenValid)
    {
        button.IsEnabled = false;
        try
        {
            var error = await _prefs.CheckPersonalKeystoreAsync();
            if (error is not null)
            {
                if (closeWhenValid)
                    MessageBox.Show(this, error, "密钥不可用", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (closeWhenValid) DialogResult = true;
        }
        finally
        {
            button.IsEnabled = true;
        }
    }
}
