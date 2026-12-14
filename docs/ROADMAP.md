# Roadmap

## Milestone 0: Foundation (in progress)

- .NET 10 WPF solution, geometry core, tests, CI and tagged portable releases.
- GitHub's `SNYK_TOKEN` is configured and CI has passed.

## Milestone 1: Maximization proof of concept

- Implemented: monitor and physical-pixel work-area discovery, JSON region layouts, Win32 positioning, an event-driven maximization experiment, disable switch and diagnostics. See [the prototype guide](PROTOTYPE.md).
- Pending validation: test restore, Shift bypass, keyboard and title-bar maximization, monitor changes, recursion prevention and elevated/unsupported windows on Windows 11. Record limitations and flicker before considering global hooks or native code.

## Milestone 2: Usable background app

- Implemented: tray lifecycle, single instance, a manual-start notice, and a per-user installer with optional startup at sign-in. Automatic startup is enabled by default in the installer. Installer and tray behavior still need end-to-end user testing.
- Remaining: richer configuration, exclusions, configurable shortcuts, advanced snapping and overlay.
- Experimental direct placement is available via Ctrl+Alt+M and Shift-drag; manual testing across applications, DPI settings and monitors remains necessary.
- A visual area editor, three removable presets and directional Win+arrow handling are implemented experimentally; physical keyboard input, editing interactions and Windows Snap compatibility remain to be verified.
- Experimental remembered window positions restore unambiguous windows at startup or when opened; real-world compatibility, identity stability and multi-window scenarios need Windows testing.

## Future: Automatic monitor layouts

- Remember the last layout selected for a recognized monitor and restore it when the monitor reconnects.
- Allow users to create, edit, order and enable or disable any number of layout rules based on an exact resolution or a range of resolutions. Apply matching rules automatically when monitors are connected or display settings change.
- Prefer a remembered monitor-specific selection when a reliable identity is available; otherwise use the first matching enabled rule, with a documented default when no rule matches. Let users override the selected layout.
- Make rule ordering visible so users can resolve overlapping ranges. Test resolution changes, multiple monitors with the same resolution, reconnecting displays and unavailable or changed monitor identities.
- Resolution alone cannot distinguish two monitors with identical dimensions. Investigate stable monitor identifiers and provide predictable fallback behavior when identification is ambiguous.

## Milestone 3: Stable release

- Compatibility testing, documentation, and explicit owner approval before 1.0.0.

## Risks

An out-of-process event hook observes maximization after Windows has performed it, which can cause flicker. Managed windows are resized normal windows, not natively maximized windows. DPI virtualization, taskbars, elevated windows and applications that manage their own bounds need real Windows testing; see the prototype guide for the current validation status.
