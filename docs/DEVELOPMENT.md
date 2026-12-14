# Local development

Use Windows 11 and the .NET 10 SDK selected by [global.json](../global.json) (10.0.100 minimum policy with latestFeature roll-forward); check `dotnet --version` from the root.

```powershell
powershell -NoProfile -File scripts/validate.ps1
dotnet run --project src/RegionManager.App
```

The script runs CI's restore, Release build and test commands in order. It does not start the app, install it, scan NuGet packages or release artifacts. Restore needs configured NuGet access or cached dependencies. Exit an already-running RegionManager instance via the tray before launching a build you intend to exercise. Follow [the prototype checklist](PROTOTYPE.md) on Windows, and [Releasing](RELEASING.md) for packaging.

After a Release build, `pwsh -NoProfile -STA -File scripts/check-area-editor.ps1` checks editor persistence with a temporary library. It requires PowerShell 7 running on a compatible .NET runtime and does not test real mouse or keyboard input.

If the normal Windows build fails because the SDK's apphost resource step leaves no `apphost.exe`, `pwsh -NoProfile -File scripts/build-local.ps1` provides a local test build in `artifacts/local-test`. It builds a native launcher separately, copies the application's compiled resources with the selected SDK's resource tooling, checks the resulting DPI manifest, and runs the unit tests and all three editor checks. It does not install or publish the app and does not replace `scripts/validate.ps1` or the Windows runtime checks. Close any process using that output directory before rebuilding it.

After that build, `pwsh -NoProfile -STA -File scripts/check-resolution-editor.ps1` checks the resolution editor's draft, split, nested divider movement, removal and persistence against a temporary file. `scripts/check-layout-alternatives.ps1` checks saving, selecting and activating alternatives. Use `-OutputDirectory src/RegionManager.App/bin/Release/net10.0-windows` with either script to check a normal Release build. These checks invoke controls directly without showing a window and they do not validate physical mouse input or display changes.
