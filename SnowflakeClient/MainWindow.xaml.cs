using System.Data.Common;
using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Snowflake.Data.Client;

namespace SnowflakeClient;

public sealed partial class MainWindow : Window
{
    private CancellationTokenSource? queryCancellation;

    public MainWindow()
    {
        InitializeComponent();
        ResultsTextBox.Header = $"Results (up to {QueryResultFormatter.MaxRows:N0} rows / {QueryResultFormatter.MaxCharacters:N0} characters)";
    }

    private async void RunButton_Click(object sender, RoutedEventArgs e)
    {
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

        queryCancellation?.Dispose();
        queryCancellation = new CancellationTokenSource();
        CancellationToken cancellationToken = queryCancellation.Token;

        SetBusy(true);
        ResultsTextBox.Text = string.Empty;
        ShowStatus("Connecting to Snowflake...", InfoBarSeverity.Informational);

        try
        {
            var stopwatch = Stopwatch.StartNew();
            // Readers can complete awaits synchronously; keep all fetching and formatting off the UI thread.
            QueryResultPreview results = await Task.Run(
                () => ExecuteQueryAsync(connectionString, query, cancellationToken), cancellationToken);
            stopwatch.Stop();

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
        catch (OperationCanceledException)
        {
            ShowStatus("Query cancelled.", InfoBarSeverity.Warning);
        }
        catch (Exception ex)
        {
            ResultsTextBox.Text = ex.ToString();
            ShowStatus(ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        queryCancellation?.Cancel();
    }

    private static async Task<QueryResultPreview> ExecuteQueryAsync(string connectionString, string query, CancellationToken cancellationToken)
    {
        await using var connection = new SnowflakeDbConnection
        {
            ConnectionString = connectionString
        };

        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using DbCommand command = connection.CreateCommand();
        command.CommandText = query;

        await using DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await QueryResultFormatter.ReadAsync(reader, cancellationToken).ConfigureAwait(false);
    }

    private void SetBusy(bool isBusy)
    {
        RunButton.IsEnabled = !isBusy;
        CancelButton.IsEnabled = isBusy;
        ConnectionStringTextBox.IsEnabled = !isBusy;
        QueryTextBox.IsEnabled = !isBusy;
    }

    private void ShowStatus(string message, InfoBarSeverity severity)
    {
        StatusInfoBar.Message = message;
        StatusInfoBar.Severity = severity;
        StatusInfoBar.IsOpen = true;
    }
}
