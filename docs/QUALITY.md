# Quality and validation

Run [local validation](DEVELOPMENT.md); the matching GitHub Actions test job restores, builds and tests the solution on Windows. The xUnit project checks Core geometry, layout validation, overlap and point selection, but does not reference the WPF app.

Use [the Windows checklist](PROTOTYPE.md#manual-windows-11-validation) for changes to hooks, shortcuts, region placement, restoration, displays or config reload. Record Windows version, app used, display arrangement/scaling and actual outcomes. Synthetic messages do not establish physical input behavior. For tray or installer changes, check startup, closing versus exiting, upgrade and uninstall in a suitable Windows test environment; do not modify the user's installed app to validate a docs-only change.

Report missing SDK, credentials or interactive access separately from regressions. The [release guide](RELEASING.md) describes the separate scanner and installer automation.
