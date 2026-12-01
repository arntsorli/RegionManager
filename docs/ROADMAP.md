# Roadmap

## Milestone 0: Foundation (in progress)

- .NET 10 WPF solution, geometry core, tests, CI and tagged portable releases.
- Configure GitHub's `SNYK_TOKEN` secret and verify the first CI run.

## Milestone 1: Maximization proof of concept

- Discover monitors and physical-pixel work areas; account for taskbars, negative coordinates and per-monitor DPI.
- Load and validate monitor-relative region layouts from JSON.
- Discover and position eligible windows using Win32; implement an event-driven maximization experiment with a disable switch and diagnostic logging.
- Test restore, Shift bypass, keyboard and title-bar maximization, monitor changes, recursion prevention and elevated/unsupported windows on Windows 11. Document limitations and flicker before adding global hooks or native code.

## Milestone 2: Usable background app

- Tray lifecycle, single instance, configuration, exclusions, shortcuts, snapping and overlay.

## Milestone 3: Stable release

- Compatibility testing, documentation, and explicit owner approval before 1.0.0.

## Risks

An out-of-process event hook may observe maximization only after Windows has performed it, causing flicker and imperfect restore behavior. DPI virtualization, taskbars, elevated windows and applications that manage their own bounds need real Windows testing. No maximization behavior has been implemented or validated yet.
