# RegionManager

RegionManager is an experimental Windows 11 tray app. Split your screens into regions, move windows between them, and remember where apps belong. See the [prototype guide](docs/PROTOTYPE.md) for controls and limitations and the [roadmap](docs/ROADMAP.md) for planned work.

## Build and test

Install the .NET 10 SDK on Windows, then run:

```powershell
powershell -NoProfile -File scripts/validate.ps1
dotnet run --project src/RegionManager.App
```

See [local development](docs/DEVELOPMENT.md) for the Windows build fallback and editor checks.

The installer offers automatic startup at sign-in, enabled by default, and adds a Start menu shortcut. Automatic startup runs quietly in the system tray. A manual launch shows a notice with an **Åpne dashbord** button; the tray icon also opens the dashboard or exits the app. Closing the dashboard keeps the app running. Exit via the tray menu before upgrading or uninstalling. Portable builds do not add themselves to startup.

## Using the dashboard

- **Skjermoppsett** shows connected displays. Select a display, divide a region, and drag the dividers. **Lagre og bruk** activates that layout for every display with the same resolution.
- **Vinduer** lets you change region assignments, restore windows, and forget saved positions.
- **Innstillinger** contains the fallback area editor, configuration folder, reload action, and shortcut guide.

New installations use three columns of 25%, 50% and 25%. Use Win + arrow to move a window between regions, Ctrl + Alt + M to place it, and Ctrl + Alt + R to restore its previous position. Hold Shift while dragging to snap or while maximizing to bypass interception.

See [release and security setup](docs/RELEASING.md). The application has no telemetry or online service requirement; CI uses GitHub Actions and Snyk.

For repository navigation and contribution guidance, see the [developer documentation](docs/README.md) and [agent guide](AGENTS.md).
