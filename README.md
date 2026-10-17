# Snowflake Client

A small unpackaged WinUI 3 desktop client for testing Snowflake connectivity with the `Snowflake.Data` NuGet package.

## Requirements

- Windows
- .NET SDK 10

Published releases are unpackaged, self-contained x64 desktop apps. Both .NET and the required Windows App SDK runtime components are bundled, so users do not need to install either runtime separately. The .NET SDK is only needed to build from source.

## Build

```powershell
dotnet build .\SnowflakeClient.slnx
```

## Run

```powershell
dotnet run --project .\SnowflakeClient\SnowflakeClient.csproj
```

Paste a Snowflake connection string, enter a query such as `select current_version();`, then choose **Run**.

Open **Settings** from the toolbar to set **Query timeout (seconds)** (default: 120 seconds; range: 1–86,400 whole seconds). Choose **Save** to apply changes, **Cancel** to discard them, or **Restore defaults** followed by **Save** to reset the timeout. Settings are available while no query is running and are saved per user in `%LOCALAPPDATA%\SnowflakeClient\settings.json` for future launches. Connection strings and queries are not saved. Missing settings use defaults; unreadable or invalid settings show a warning and use defaults.

The timeout limits Snowflake command execution; connection setup and result downloads can take additional time. A timeout is reported separately from a user cancellation.

Choose **Cancel** to request cancellation without blocking the interface. The status changes to **Cancelling query...**, and Run stays disabled until execution and cancellation callbacks finish. Closing the window requests cancellation too: the window hides immediately, and the app allows up to five seconds for cancellation and connection cleanup before exiting. Cancellation is best effort when the server or network is unavailable.

Results are previewed up to 1,000 rows and 100,000 characters, including column headers, tabs, and line endings. Only complete rows are displayed. The status bar shows the displayed row count and warns when results are truncated; a row that cannot fit is omitted. Fetching and formatting run off the UI thread. These limits bound the displayed preview, not the work performed by Snowflake or the driver's internal buffers. Use a SQL `LIMIT` when you also want to restrict the query itself.

## Test

```powershell
dotnet test .\SnowflakeClient.slnx -p:Platform=x64
```

The formatter, cancellation lifecycle, and settings tests run without Snowflake credentials or a WinUI session.

## Publish

```powershell
dotnet publish .\SnowflakeClient\SnowflakeClient.csproj --configuration Release --runtime win-x64 --self-contained true --output .\artifacts\publish -p:Platform=x64 -p:WindowsAppSDKSelfContained=true -p:PublishSingleFile=true -p:EnableMsixTooling=true -p:DebugType=None -p:DebugSymbols=false
```

The project enables single-file compression and references only the WinUI component packages and their required dependencies, avoiding the unused AI, ML, search, and widget components of the full Windows App SDK package. Compression reduces the distributed EXE size; dependencies are extracted at launch, and decompression can add startup overhead. The GitHub release workflow uses the same project settings. Trimming and Native AOT are not enabled.

## GitHub Release

Pushing a version tag such as `v1.0.0` runs the GitHub Actions workflow and creates a GitHub Release with a self-contained Windows x64 `SnowflakeClient.exe`.

```powershell
git tag v1.0.0
git push origin v1.0.0
```
