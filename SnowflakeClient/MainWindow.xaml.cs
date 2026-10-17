using System.Data.Common;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Snowflake.Data.Client;

namespace SnowflakeClient;

public sealed partial class MainWindow : Window
{
    private QueryExecution<QueryResultPreview>? activeQuery;
    private readonly SettingsStore settingsStore = new();
    private AppSettings settings = new();
    private bool settingsLoaded;
    private bool isSettingsOpen;
    private bool isClosing;

    public MainWindow()
    {
        InitializeComponent();
        ResultsTextBox.Header = $"Results (up to {QueryResultFormatter.MaxRows:N0} rows / {QueryResultFormatter.MaxCharacters:N0} characters)";
        AppWindow.Closing += AppWindow_Closing;
        Closed += MainWindow_Closed;
    }

    private async void RootGrid_Loaded(object sender, RoutedEventArgs args)
    {
        RootGrid.Loaded -= RootGrid_Loaded;
        try
        {
            settings = await settingsStore.LoadAsync();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            ShowStatus($"Saved settings could not be loaded. Using defaults. {ex.Message}", InfoBarSeverity.Warning);
        }
        finally
        {
            settingsLoaded = true;
            SetBusy(false);
        }
    }

    private async void SettingsButton_Click(object sender, RoutedEventArgs args)
    {
        if (!settingsLoaded || activeQuery is not null || isClosing || isSettingsOpen)
        {
            return;
        }

        isSettingsOpen = true;
        try
        {
            var dialog = new SettingsDialog(settings, settingsStore) { XamlRoot = RootGrid.XamlRoot };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                settings = dialog.Settings;
                ShowStatus("Settings saved.", InfoBarSeverity.Success);
            }
        }
        catch (Exception) when (isClosing)
        {
            // The window can close while the dialog is open.
        }
        finally
        {
            isSettingsOpen = false;
        }
    }

    private async void RunButton_Click(object sender, RoutedEventArgs e)
    {
        if (!settingsLoaded || activeQuery is not null || isClosing || isSettingsOpen)
        {
            return;
        }

        string connectionString = ConnectionStringTextBox.Text.Trim();
        string query = QueryTextBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            ShowStatus("Enter a Snowflake connection string before running a query.", InfoBarSeverity.Warning);
            return;
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            ShowStatus("Enter a query before running.", InfoBarSeverity.Warning);
            return;
        }

        int timeoutSeconds = settings.QueryTimeoutSeconds;
        var stopwatch = Stopwatch.StartNew();
        var execution = new QueryExecution<QueryResultPreview>(
            token => ExecuteQueryAsync(connectionString, query, timeoutSeconds, token));
        activeQuery = execution;

        SetBusy(true);
        ResultsTextBox.Text = string.Empty;
        ShowStatus("Connecting to Snowflake...", InfoBarSeverity.Informational);

        try
        {
            QueryResultPreview results = await execution.Completion;
            stopwatch.Stop();

            if (isClosing)
            {
                return;
            }

            ResultsTextBox.Text = results.Text;
            string rowSummary = results.DisplayedRows is int rowCount
                ? $" {rowCount:N0} row{(rowCount == 1 ? string.Empty : "s")} displayed."
                : string.Empty;
            string truncationSummary = results.TruncationReason is string reason
                ? $" Results truncated: {reason}"
                : string.Empty;
            ShowStatus(
                $"Query completed in {stopwatch.Elapsed.TotalSeconds:0.00} seconds.{rowSummary}{truncationSummary}",
                results.TruncationReason is null ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
        }
        catch (OperationCanceledException ex)
        {
            ShowStatus(execution.IsCancellationRequested
                ? "Query cancelled."
                : $"Query timed out or was interrupted: {ex.InnerException?.Message ?? ex.Message}",
                InfoBarSeverity.Warning);
        }
        catch (Exception ex)
        {
            if (!isClosing)
            {
                ResultsTextBox.Text = ex.ToString();
                ShowStatus(ex.Message, InfoBarSeverity.Error);
            }
        }
        finally
        {
            activeQuery = null;
            SetBusy(false);
        }
    }

    private async void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        if (activeQuery is not { } execution || isClosing)
        {
            return;
        }

        CancelButton.IsEnabled = false;
        ShowStatus("Cancelling query...", InfoBarSeverity.Informational);
        await CancelQueryAsync(execution);
    }

    private async Task CancelQueryAsync(QueryExecution<QueryResultPreview> execution)
    {
        try
        {
            await execution.CancelAsync();
        }
        catch (Exception ex)
        {
            // A late callback failure must not overwrite the status of a subsequent query.
            if (ReferenceEquals(activeQuery, execution))
            {
                ShowStatus($"Cancellation request failed: {ex.Message}", InfoBarSeverity.Error);
            }
        }
    }

    private async void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (activeQuery is not { } execution)
        {
            return;
        }

        args.Cancel = true;
        if (isClosing)
        {
            return;
        }

        isClosing = true;
        sender.Hide();
        try
        {
            // Keep the process alive briefly to send the abort request and release the connection.
            await Task.WhenAll(CancelQueryAsync(execution), execution.Completion)
                .WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (OperationCanceledException)
        {
            // Expected when the active query observes the close request.
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Query cleanup during shutdown: {ex.Message}");
        }
        finally
        {
            AppWindow.Closing -= AppWindow_Closing;
            Close();
        }
    }

    private async void MainWindow_Closed(object sender, WindowEventArgs args)
    {
        isClosing = true;
        if (activeQuery is { } execution)
        {
            await CancelQueryAsync(execution);
        }
    }

    private static async Task<QueryResultPreview> ExecuteQueryAsync(
        string connectionString, string query, int timeoutSeconds, CancellationToken cancellationToken)
    {
        await using var connection = new SnowflakeDbConnection
        {
            ConnectionString = connectionString
        };

        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using DbCommand command = connection.CreateCommand();
        command.CommandText = query;
        command.CommandTimeout = timeoutSeconds;

        await using DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await QueryResultFormatter.ReadAsync(reader, cancellationToken).ConfigureAwait(false);
    }

    private void SetBusy(bool isBusy)
    {
        if (isClosing)
        {
            return;
        }

        RunButton.IsEnabled = !isBusy;
        CancelButton.IsEnabled = isBusy;
        ConnectionStringTextBox.IsEnabled = !isBusy;
        QueryTextBox.IsEnabled = !isBusy;
        SettingsButton.IsEnabled = !isBusy;
    }

    private void ShowStatus(string message, InfoBarSeverity severity)
    {
        if (isClosing)
        {
            return;
        }

        StatusInfoBar.Message = message;
        StatusInfoBar.Severity = severity;
        StatusInfoBar.IsOpen = true;
    }
}
