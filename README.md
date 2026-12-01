# RegionManager

A planned native Windows 11 window manager for configurable monitor regions. This repository currently contains only an initial .NET/WPF foundation; it does **not** manage windows yet. See [the roadmap](docs/ROADMAP.md).

## Build and test

Install the .NET 10 SDK on Windows, then run:

```powershell
dotnet restore RegionManager.sln
dotnet test RegionManager.sln --configuration Release
dotnet run --project src/RegionManager.App
```

See [release and security setup](docs/RELEASING.md). The application has no telemetry or online service requirement; CI uses GitHub Actions and Snyk.
