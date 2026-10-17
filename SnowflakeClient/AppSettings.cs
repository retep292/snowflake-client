namespace SnowflakeClient;

internal sealed record AppSettings
{
    public const int DefaultQueryTimeoutSeconds = 120;
    public const int MinimumQueryTimeoutSeconds = 1;
    public const int MaximumQueryTimeoutSeconds = 86_400;

    public int QueryTimeoutSeconds { get; init; } = DefaultQueryTimeoutSeconds;

    public static bool IsValidQueryTimeout(double value) =>
        double.IsFinite(value)
        && value >= MinimumQueryTimeoutSeconds
        && value <= MaximumQueryTimeoutSeconds
        && value == Math.Truncate(value);
}
