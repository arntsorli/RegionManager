# ScreenBuddy / RegionManager

Windows 11 window management prototype. The checkout is ScreenBuddy; the solution and installed app are named RegionManager.

- Read [docs/README.md](docs/README.md) and only the guidance relevant to the task. Use the nearest AGENTS.md for module-specific constraints.
- Leave WPF, Win32 interop and tray lifecycle in the app project; keep deterministic geometry/configuration in Core and covered by xUnit.
- Preserve prototype behavior and existing user work unless the task expressly changes it. Never commit, push, tag or release as part of local validation.
- On Windows with the pinned .NET 10 SDK, run `powershell -NoProfile -File scripts/validate.ps1`. Run the relevant checks in [the prototype guide](docs/PROTOTYPE.md) for runtime changes; automated tests alone do not verify window management.
- Done means a scoped diff, validation or a concrete blocker, and documentation updated when behavior, architecture or commands change.
- Use [specs](docs/specs/README.md) when intended behavior is unclear, [plans](docs/plans/README.md) for work that spans sessions, and [ADRs](docs/adr/README.md) for consequential architecture decisions. Put reusable workflows in [.agents/skills](.agents/skills). Do not invent historical decisions.
