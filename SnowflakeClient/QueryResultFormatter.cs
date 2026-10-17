using System.Data.Common;
using System.Text;

namespace SnowflakeClient;

internal sealed record QueryResultPreview(string Text, int? DisplayedRows, string? TruncationReason = null);

internal static class QueryResultFormatter
{
    public const int MaxRows = 1_000;
    public const int MaxCharacters = 100_000;

    public static async Task<QueryResultPreview> ReadAsync(DbDataReader reader, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (reader.FieldCount == 0)
        {
            return new QueryResultPreview($"No result set returned. Records affected: {reader.RecordsAffected}", null);
        }

        var output = new StringBuilder();

        for (int i = 0; i < reader.FieldCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ((i > 0 && !TryAppend(output, "\t")) || !TryAppend(output, reader.GetName(i)))
            {
                return HeadersTooLarge();
            }
        }

        if (!TryAppend(output, Environment.NewLine))
        {
            return HeadersTooLarge();
        }

        int displayedRows = 0;
        // Read one extra row to distinguish an exact fit from a truncated result.
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (displayedRows == MaxRows)
            {
                return new QueryResultPreview(output.ToString(), displayedRows,
                    $"The {MaxRows:N0}-row display limit was reached.");
            }

            int rowStart = output.Length;
            if (!await TryAppendRowAsync(output, reader, cancellationToken).ConfigureAwait(false))
            {
                // Keep only complete rows, including their separators and line endings.
                output.Length = rowStart;
                return new QueryResultPreview(output.ToString(), displayedRows,
                    $"The next row does not fit within the {MaxCharacters:N0}-character display limit (including headers).");
            }

            displayedRows++;
        }

        return new QueryResultPreview(output.ToString(), displayedRows);
    }

    private static async Task<bool> TryAppendRowAsync(StringBuilder output, DbDataReader reader, CancellationToken cancellationToken)
    {
        for (int i = 0; i < reader.FieldCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (i > 0 && !TryAppend(output, "\t"))
            {
                return false;
            }

            if (!await reader.IsDBNullAsync(i, cancellationToken).ConfigureAwait(false)
                && !TryAppend(output, reader.GetValue(i)?.ToString()))
            {
                return false;
            }
        }

        return TryAppend(output, Environment.NewLine);
    }

    private static bool TryAppend(StringBuilder output, string? value)
    {
        if ((value?.Length ?? 0) > MaxCharacters - output.Length)
        {
            return false;
        }

        output.Append(value);
        return true;
    }

    private static QueryResultPreview HeadersTooLarge() => new(string.Empty, 0,
        $"The column headers do not fit within the {MaxCharacters:N0}-character display limit.");
}
