using System.Data;
using Xunit;

namespace SnowflakeClient.Tests;

public sealed class QueryResultFormatterTests
{
    [Fact]
    public async Task EmptyResultPreservesHeadersAndReportsZeroRows()
    {
        using var table = CreateTable();
        using var reader = table.CreateDataReader();

        var result = await QueryResultFormatter.ReadAsync(reader, CancellationToken.None);

        Assert.Equal($"VALUE{Environment.NewLine}", result.Text);
        Assert.Equal(0, result.DisplayedRows);
        Assert.Null(result.TruncationReason);
    }

    [Theory]
    [InlineData(QueryResultFormatter.MaxRows - 1, false)]
    [InlineData(QueryResultFormatter.MaxRows, false)]
    [InlineData(QueryResultFormatter.MaxRows + 1, true)]
    public async Task RowLimitOnlyReportsTruncationWhenMoreRowsExist(int rowCount, bool truncated)
    {
        using var table = CreateTable();
        for (int i = 0; i < rowCount; i++)
        {
            table.Rows.Add(i.ToString());
        }
        using var reader = table.CreateDataReader();

        var result = await QueryResultFormatter.ReadAsync(reader, CancellationToken.None);

        Assert.Equal(Math.Min(rowCount, QueryResultFormatter.MaxRows), result.DisplayedRows);
        Assert.Equal(truncated, result.TruncationReason is not null);
        Assert.Equal(result.DisplayedRows + 1,
            result.Text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Length);
        if (truncated)
        {
            // Only the single lookahead row has been read, rather than draining the result set.
            Assert.Equal(QueryResultFormatter.MaxRows.ToString(), reader.GetString(0));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CharacterLimitIncludesHeadersAndLineEndings(bool hasExtraRow)
    {
        using var table = CreateTable();
        int valueLength = QueryResultFormatter.MaxCharacters - "VALUE".Length - 2 * Environment.NewLine.Length;
        table.Rows.Add(new string('x', valueLength));
        if (hasExtraRow)
        {
            table.Rows.Add("extra");
        }
        using var reader = table.CreateDataReader();

        var result = await QueryResultFormatter.ReadAsync(reader, CancellationToken.None);

        Assert.Equal(QueryResultFormatter.MaxCharacters, result.Text.Length);
        Assert.Equal(1, result.DisplayedRows);
        Assert.Equal(hasExtraRow, result.TruncationReason is not null);
        Assert.EndsWith(Environment.NewLine, result.Text);
    }

    [Fact]
    public async Task OversizedFirstValueIsNotAddedToThePreview()
    {
        using var table = CreateTable();
        table.Rows.Add(new string('x', QueryResultFormatter.MaxCharacters * 2));
        table.Rows.Add("must not be read");
        using var reader = table.CreateDataReader();

        var result = await QueryResultFormatter.ReadAsync(reader, CancellationToken.None);

        Assert.Equal($"VALUE{Environment.NewLine}", result.Text);
        Assert.Equal(0, result.DisplayedRows);
        Assert.NotNull(result.TruncationReason);
        Assert.True(reader.Read());
        Assert.Equal("must not be read", reader.GetString(0));
    }

    [Fact]
    public async Task IncompleteRowIsRemovedWhenItsLaterColumnExceedsTheLimit()
    {
        using var table = CreateTable();
        table.Columns.Add("SECOND", typeof(string));
        table.Rows.Add("keep", "this");
        table.Rows.Add("discard", new string('x', QueryResultFormatter.MaxCharacters));
        using var reader = table.CreateDataReader();

        var result = await QueryResultFormatter.ReadAsync(reader, CancellationToken.None);

        Assert.Equal($"VALUE\tSECOND{Environment.NewLine}keep\tthis{Environment.NewLine}", result.Text);
        Assert.Equal(1, result.DisplayedRows);
        Assert.NotNull(result.TruncationReason);
    }

    [Fact]
    public async Task RowIsRemovedWhenOnlyItsLineEndingExceedsTheLimit()
    {
        using var table = CreateTable();
        int valueLength = QueryResultFormatter.MaxCharacters - "VALUE".Length - Environment.NewLine.Length;
        table.Rows.Add(new string('x', valueLength));
        using var reader = table.CreateDataReader();

        var result = await QueryResultFormatter.ReadAsync(reader, CancellationToken.None);

        Assert.Equal($"VALUE{Environment.NewLine}", result.Text);
        Assert.Equal(0, result.DisplayedRows);
        Assert.NotNull(result.TruncationReason);
    }

    [Fact]
    public async Task OversizedHeadersAreNotAddedToThePreview()
    {
        using var table = new DataTable();
        table.Columns.Add(new string('x', QueryResultFormatter.MaxCharacters), typeof(string));
        using var reader = table.CreateDataReader();

        var result = await QueryResultFormatter.ReadAsync(reader, CancellationToken.None);

        Assert.Empty(result.Text);
        Assert.Equal(0, result.DisplayedRows);
        Assert.NotNull(result.TruncationReason);
    }

    [Fact]
    public async Task NoResultSetPreservesTheAffectedRecordMessage()
    {
        using var table = new DataTable();
        using var reader = table.CreateDataReader();

        var result = await QueryResultFormatter.ReadAsync(reader, CancellationToken.None);

        Assert.Equal($"No result set returned. Records affected: {reader.RecordsAffected}", result.Text);
        Assert.Null(result.DisplayedRows);
        Assert.Null(result.TruncationReason);
    }

    [Fact]
    public async Task CancelledReadDoesNotProduceASuccessfulPreview()
    {
        using var table = CreateTable();
        using var reader = table.CreateDataReader();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => QueryResultFormatter.ReadAsync(reader, cancellation.Token));
    }

    private static DataTable CreateTable()
    {
        var table = new DataTable();
        table.Columns.Add("VALUE", typeof(string));
        return table;
    }
}
