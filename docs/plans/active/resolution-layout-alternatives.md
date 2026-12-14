# Saved alternatives per resolution

## Objective

Allow several saved split layouts for a physical resolution while applying exactly one at a time. Keep window-to-region history separate for each layout and preserve existing single-layout data.

## Constraints

- Existing `resolution-layouts.json` and `window-regions.json` must remain readable without discarding old region identifiers.
- Switching or editing layouts must not overwrite another layout or its window associations.
- Screens with the same physical resolution share the active layout.
- Geometry and persistence rules belong in Core; the dashboard and Windows behavior remain in App.
- Do not install, publish, commit or change the user's existing data during validation.

## Steps

1. Done: extend the resolution layout model with stable layout identities, names and one active selection per resolution; load old files without losing their region IDs. Add Core tests.
2. Done: scope region assignments to layouts, preserve legacy assignments and make restoration use only the active layout. Cover switching and old-data migration with Core tests.
3. Done in code: add dashboard controls to create, select, name and activate saved layouts while protecting unsaved drafts. Update remembered-window controls to show their layout.
4. In progress: the local build, 46 Core tests, direct editor checks and isolated switching/restoration checks pass. The normal validation script still fails at the SDK apphost step. Physical UI, shortcuts and monitor reconnection require separate Windows checks.

## Status

Implementation started 2026-12-13. Core layout and assignment models preserve older data and support one active layout among named alternatives. The dashboard can create, select, name and activate alternatives. The isolated switch test retained an older assignment and restored its region after switching back. Interactive desktop validation is currently unavailable because Computer Use rejected opening the application.
