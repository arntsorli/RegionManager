# Maximization proof of concept

This experiment runs as a normal user without injecting code. It listens for out-of-context WinEvent location changes, checks whether a visible top-level window with a maximize button is maximized, obtains its prior normal placement and moves it to the region with the greatest overlap on its monitor. Monitor and work-area coordinates are physical pixels; the process opts into per-monitor DPI awareness. Monitor information is queried again for every maximize event.

## Configuration

On first start, `%LOCALAPPDATA%\RegionManager\layouts.json` contains a `*` fallback with two equal columns. Edit this file and select **Reload configuration**; an invalid edit is rejected and the previous configuration stays active. The window lists Windows device names such as `\\.\DISPLAY1` and the detected monitor and work-area rectangles. Configuration device names are JSON strings, so each backslash must be escaped:

```json
{
  "monitors": [
    {
      "device": "\\\\.\\DISPLAY1",
      "regions": [
        { "x": 0, "y": 0, "width": 0.25, "height": 1 },
        { "x": 0.25, "y": 0, "width": 0.5, "height": 1 },
        { "x": 0.75, "y": 0, "width": 0.25, "height": 1 }
      ]
    },
    {
      "device": "*",
      "regions": [ { "x": 0, "y": 0, "width": 1, "height": 1 } ]
    }
  ]
}
```

Coordinates and sizes are fractions of the monitor's **work area**, between zero and one. Specific devices take precedence over `*`. Areas can overlap; the first region wins an overlap tie. With no matching monitor or no intersection, Windows maximization is left alone. Device names can change across reconnects; persistent monitor identification and automatic resolution rules are future work.

## Controls and limitations

- The app runs in the system tray; closing the dashboard hides it. Use the tray menu to reopen the dashboard or exit. The installer enables startup on sign-in by default unless the option is unchecked; Windows Startup Apps can also disable it. Automatic startup is silent; manual starts show a notice with a dashboard button. Portable builds do not configure startup.
- Untick **Enable region management** to stop intercepting new maximizations and direct placement. Existing windows stay where they are. Exiting from the tray removes event hooks and hotkeys.
- Ctrl+Alt+M places the foreground window directly in the region with the most overlap; for an already maximized window, its previous normal placement is used. Hold Shift while dragging a window and releasing the mouse over a region to place it there. Keep Shift held until the window snaps because the event is delivered asynchronously. Shift-resizing and ordinary dragging are not intended to snap. Dragging across displays with different DPI can change the window's pixel size and may not snap.
- Hold Shift at the time the maximize event is processed to bypass interception. This is timing-sensitive because WinEvents are asynchronous.
- Ctrl+Alt+R restores the foreground window's saved placement from before the last snap or maximize. If another application owns a shortcut, the status reports that it is unavailable. A manual move or resize discards the saved placement. Both shortcuts are currently fixed and not configurable.
- After interception, the target is a resized **normal** window, not a truly maximized window. Its maximize button and title-bar drag therefore do not behave exactly as in native maximization. The OS may display the fully maximized window briefly before it is resized, producing flicker. Some applications, custom title bars, Windows Snap, elevated windows, and windows that refuse resize or repositioning may not work. No admin elevation is requested.
- The selected region uses the last normal placement reported by Windows, not necessarily the current cursor position. The window is ignored if the old rectangle does not overlap any configured region.
- Diagnostics are appended to `%LOCALAPPDATA%\RegionManager\diagnostics.log`. Log entries contain window handles, process IDs, monitor names and coordinates; they do not intentionally include window titles.

## Manual Windows 11 validation

Build and run the application on Windows 11. Use ordinary, non-elevated test windows and record applications, display resolutions, scaling factors and results:

1. Confirm all monitors and work areas are listed, including a monitor left of the primary and any monitor with a taskbar. Edit the configuration to split the work area and reload it; verify invalid values show an error without replacing the working layout.
2. Put a normal test window mostly inside each region and maximize it using the title-bar button, title-bar double-click and Win+Up. Record resulting bounds, delay, flicker and unsupported applications.
3. With a managed window active, press Ctrl+Alt+R and compare its restored bounds to the bounds before maximization. Repeat after manually moving or resizing the managed window. Try multiple windows and overlapping regions.
4. Hold Shift through the maximize operation; verify full-monitor maximization. Untick the enable box and verify another window can maximize normally; re-enable it and retry.
5. Repeat with displays of different resolutions and DPI scaling, including negative coordinates and different taskbar locations. Disconnect/reconnect a secondary display and repeat; verify the monitor list updates.
6. Try an elevated window and a window with a custom title bar; record whether each is ignored or fails gracefully. Close the application and confirm subsequent maximizations are unaffected.
7. Move a normal window mostly over a region and press Ctrl+Alt+M, then Ctrl+Alt+R. Test Shift-drag to a different region, ordinary dragging without Shift, and Shift-resizing. Verify only the intended actions snap and that disabling region management blocks both direct placement methods.

Do not treat build or unit-test success as proof of these Windows behaviors. Record actual results and limitations before declaring the milestone validated.

### Results recorded 2026-12-03

On Windows 11 Pro (build 26300), an automated test with a standard WinForms window on a 1920 × 1032 work area confirmed that programmatically maximizing a 300 × 240 window moved it into the default 960 × 1032 region. Sending the application's restore-hotkey message while that window was in the foreground restored its original position and size. This verifies neither physical shortcut handling nor title-bar and keyboard input, Shift bypass, multiple monitors, mixed DPI, taskbar variants, flicker, display reconnection or elevated/custom windows. Those checks remain outstanding.

A second controlled test sent the placement and restore hotkey messages to the app and verified both bounds. Synthetic move-start and move-end notifications showed that a move without Shift remained unsnapped and that a move with Shift held snapped to the region under the pointer. These tests do not validate physical keyboard or mouse input and do not measure flicker.

Technical references: [SetWinEventHook](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-setwineventhook), [WinEvent constants](https://learn.microsoft.com/windows/win32/winauto/event-constants), [WINDOWPLACEMENT](https://learn.microsoft.com/windows/win32/api/winuser/ns-winuser-windowplacement).
