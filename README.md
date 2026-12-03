# RegionManager

An experimental native Windows 11 window manager for configurable monitor regions. The first proof of concept intercepts some maximize events and places windows in configurable regions. It is not yet a complete window manager; see [the roadmap](docs/ROADMAP.md) and [proof-of-concept guide](docs/PROTOTYPE.md) for limitations and testing.

## Build and test

Install the .NET 10 SDK on Windows, then run:

```powershell
dotnet restore RegionManager.sln
dotnet test RegionManager.sln --configuration Release
dotnet run --project src/RegionManager.App
```

The installer offers automatic startup at sign-in, enabled by default, and adds a Start menu shortcut. Automatic startup runs quietly in the system tray. A manual launch shows a notice with an **Åpne dashbord** button; the tray icon also opens the dashboard or exits the app. Closing the dashboard keeps the app running. Exit via the tray menu before upgrading or uninstalling. Portable builds do not add themselves to startup.

The dashboard shows detected monitors, and the application creates `%LOCALAPPDATA%\RegionManager\layouts.json` on first run. It defaults to two equal regions. Edit the file and use **Reload configuration** to change the layout. Press Ctrl+Alt+M to place the foreground window directly, or hold Shift while dragging and releasing it over a region. Hold Shift while maximizing to bypass region handling; Ctrl+Alt+R restores the saved placement.

See [release and security setup](docs/RELEASING.md). The application has no telemetry or online service requirement; CI uses GitHub Actions and Snyk.
