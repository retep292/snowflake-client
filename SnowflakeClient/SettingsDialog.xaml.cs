using Microsoft.UI.Xaml.Controls;

namespace SnowflakeClient;

public sealed partial class SettingsDialog : ContentDialog
{
    private readonly SettingsStore store;

    internal AppSettings Settings { get; private set; }

    internal SettingsDialog(AppSettings settings, SettingsStore store)
    {
        InitializeComponent();
        this.store = store;
        Settings = settings;
        QueryTimeoutNumberBox.Minimum = AppSettings.MinimumQueryTimeoutSeconds;
        QueryTimeoutNumberBox.Maximum = AppSettings.MaximumQueryTimeoutSeconds;
        QueryTimeoutNumberBox.Value = settings.QueryTimeoutSeconds;
    }

    private async void Save_Click(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        args.Cancel = true;
        double timeoutValue = QueryTimeoutNumberBox.Value;
        if (!AppSettings.IsValidQueryTimeout(timeoutValue))
        {
            ShowError($"Enter a whole number between {AppSettings.MinimumQueryTimeoutSeconds:N0} and {AppSettings.MaximumQueryTimeoutSeconds:N0} seconds.");
            return;
        }

        var deferral = args.GetDeferral();
        try
        {
            IsPrimaryButtonEnabled = false;
            IsSecondaryButtonEnabled = false;
            QueryTimeoutNumberBox.IsEnabled = false;
            var updatedSettings = Settings with { QueryTimeoutSeconds = (int)timeoutValue };
            await store.SaveAsync(updatedSettings);
            Settings = updatedSettings;
            args.Cancel = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowError($"Settings could not be saved. {ex.Message}");
        }
        finally
        {
            IsPrimaryButtonEnabled = true;
            IsSecondaryButtonEnabled = true;
            QueryTimeoutNumberBox.IsEnabled = true;
            deferral.Complete();
        }
    }

    private void RestoreDefaults_Click(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        args.Cancel = true;
        QueryTimeoutNumberBox.Value = AppSettings.DefaultQueryTimeoutSeconds;
        ValidationInfoBar.IsOpen = false;
    }

    private void ShowError(string message)
    {
        ValidationInfoBar.Message = message;
        ValidationInfoBar.IsOpen = true;
    }
}
