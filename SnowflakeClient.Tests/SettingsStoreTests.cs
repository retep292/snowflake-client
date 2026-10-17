using System.Text.Json;
using Xunit;

namespace SnowflakeClient.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"SnowflakeClient-settings-tests-{Guid.NewGuid():N}");

    public SettingsStoreTests()
    {
        Directory.CreateDirectory(directory);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(120, true)]
    [InlineData(86400, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(86401, false)]
    [InlineData(1.5, false)]
    [InlineData(double.NaN, false)]
    [InlineData(double.PositiveInfinity, false)]
    public void TimeoutValidationAcceptsOnlyWholeSecondsWithinBounds(double value, bool expected)
    {
        Assert.Equal(expected, AppSettings.IsValidQueryTimeout(value));
    }

    [Fact]
    public async Task FirstLaunchUsesDefaultsWithoutCreatingAFile()
    {
        string path = Path.Combine(directory, "missing", "settings.json");
        var store = new SettingsStore(path);

        var settings = await store.LoadAsync();

        Assert.Equal(AppSettings.DefaultQueryTimeoutSeconds, settings.QueryTimeoutSeconds);
        Assert.False(File.Exists(path));
        Assert.False(Directory.Exists(Path.GetDirectoryName(path)));
    }

    [Fact]
    public async Task SavedSettingsAreLoadedByANewStoreAndCanBeReplaced()
    {
        string path = Path.Combine(directory, "settings.json");
        var store = new SettingsStore(path);
        await store.SaveAsync(new AppSettings { QueryTimeoutSeconds = 45 });

        Assert.Equal(45, (await new SettingsStore(path).LoadAsync()).QueryTimeoutSeconds);

        await store.SaveAsync(new AppSettings { QueryTimeoutSeconds = 300 });

        Assert.Equal(300, (await new SettingsStore(path).LoadAsync()).QueryTimeoutSeconds);
        Assert.Equal(path, Assert.Single(Directory.GetFiles(directory)));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"QueryTimeoutSeconds\":\"invalid\"}")]
    public async Task MalformedSettingsReportAnErrorInsteadOfSilentlyReplacingTheFile(string json)
    {
        string path = Path.Combine(directory, "settings.json");
        await File.WriteAllTextAsync(path, json);

        await Assert.ThrowsAsync<JsonException>(() => new SettingsStore(path).LoadAsync());

        Assert.Equal(json, await File.ReadAllTextAsync(path));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{\"QueryTimeoutSeconds\":0}")]
    [InlineData("{\"QueryTimeoutSeconds\":86401}")]
    public async Task InvalidSavedValuesReportAnError(string json)
    {
        string path = Path.Combine(directory, "settings.json");
        await File.WriteAllTextAsync(path, json);

        await Assert.ThrowsAsync<InvalidDataException>(() => new SettingsStore(path).LoadAsync());
    }

    [Fact]
    public async Task MissingPropertiesUseDefaultsAndUnknownPropertiesAreIgnored()
    {
        string path = Path.Combine(directory, "settings.json");
        await File.WriteAllTextAsync(path, "{\"FutureSetting\":true}");

        var settings = await new SettingsStore(path).LoadAsync();

        Assert.Equal(AppSettings.DefaultQueryTimeoutSeconds, settings.QueryTimeoutSeconds);
    }

    [Fact]
    public async Task InvalidSavePreservesThePreviouslySavedSettings()
    {
        string path = Path.Combine(directory, "settings.json");
        var store = new SettingsStore(path);
        await store.SaveAsync(new AppSettings { QueryTimeoutSeconds = 60 });

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => store.SaveAsync(new AppSettings { QueryTimeoutSeconds = -1 }));

        Assert.Equal(60, (await store.LoadAsync()).QueryTimeoutSeconds);
        Assert.Equal(path, Assert.Single(Directory.GetFiles(directory)));
    }

    [Fact]
    public async Task FailedReplacementRemovesTheTemporaryFile()
    {
        string path = Path.Combine(directory, "settings.json");
        Directory.CreateDirectory(path);
        try
        {
            var failure = await Record.ExceptionAsync(
                () => new SettingsStore(path).SaveAsync(new AppSettings()));
            Assert.True(failure is IOException or UnauthorizedAccessException,
                $"Expected a file replacement error, received {failure?.GetType().Name ?? "no exception"}.");

            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(path);
        }
    }

    public void Dispose()
    {
        foreach (string file in Directory.EnumerateFiles(directory))
        {
            File.Delete(file);
        }
        Directory.Delete(directory);
    }
}
