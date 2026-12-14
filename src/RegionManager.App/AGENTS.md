# Windows app scope

Read [architecture](../../docs/ARCHITECTURE.md) and [Windows validation](../../docs/PROTOTYPE.md). Keep P/Invoke in NativeMethods and testable selection rules in Core. Preserve physical-pixel coordinates and the conversion from saved Windows placement to screen coordinates. Review callback lifetime, registration/unregistration, single-instance behavior and tray-only startup when changing native integration. Do not add elevation or injection. Use ordinary non-elevated test windows when validating behavior.
