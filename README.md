# Snowflake Client

A small unpackaged WinUI 3 desktop client for testing Snowflake connectivity with the `Snowflake.Data` NuGet package.

## Requirements

- Windows
- .NET SDK 10

The app is built as an unpackaged, self-contained x64 desktop app, so it does not require a separately installed Windows App Runtime for normal x64 builds.

## Build

```powershell
dotnet build .\SnowflakeClient.slnx
```

## Run

```powershell
dotnet run --project .\SnowflakeClient\SnowflakeClient.csproj
```

Paste a Snowflake connection string, enter a query such as `select current_version();`, then choose **Run**.

Results are previewed up to 1,000 rows and 100,000 characters, including column headers, tabs, and line endings. Only complete rows are displayed. The status bar shows the displayed row count and warns when results are truncated; a row that cannot fit is omitted. Fetching and formatting run off the UI thread. These limits bound the displayed preview, not the work performed by Snowflake or the driver's internal buffers. Use a SQL `LIMIT` when you also want to restrict the query itself.

## Test

```powershell
dotnet test .\SnowflakeClient.slnx -p:Platform=x64
```

The formatter tests run without Snowflake credentials or a WinUI session.

## GitHub Release

Pushing a version tag such as `v1.0.0` runs the GitHub Actions workflow and creates a GitHub Release with a self-contained Windows x64 `SnowflakeClient.exe`.

```powershell
git tag v1.0.0
git push origin v1.0.0
```
