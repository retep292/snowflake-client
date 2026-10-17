using System.Text.Json;

namespace SnowflakeClient;

internal sealed class SettingsStore
{
    private readonly string filePath;

    public SettingsStore(string? filePath = null)
    {
        this.filePath = Path.GetFullPath(filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SnowflakeClient", "settings.json"));
    }

    public async Task<AppSettings> LoadAsync()
    {
        try
        {
            await using var stream = File.OpenRead(filePath);
            var settings = await JsonSerializer.DeserializeAsync<AppSettings>(stream).ConfigureAwait(false);
            if (settings is null || !AppSettings.IsValidQueryTimeout(settings.QueryTimeoutSeconds))
            {
                throw new InvalidDataException("The saved query timeout is invalid.");
            }

            return settings;
        }
        catch (FileNotFoundException)
        {
            return new AppSettings();
        }
        catch (DirectoryNotFoundException)
        {
            return new AppSettings();
        }
    }

    public async Task SaveAsync(AppSettings settings)
    {
        if (!AppSettings.IsValidQueryTimeout(settings.QueryTimeoutSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "The query timeout is invalid.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        string temporaryPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 4096, FileOptions.Asynchronous))
            {
                await JsonSerializer.SerializeAsync(stream, settings).ConfigureAwait(false);
            }

            // Replace the complete file so an interrupted save cannot leave partial JSON.
            File.Move(temporaryPath, filePath, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
