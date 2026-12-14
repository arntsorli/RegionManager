---
name: implement-feature
description: Implement a scoped RegionManager feature, choosing the correct boundary between Core and Windows integration.
---

# implement feature

Read [product](../../../docs/PRODUCT.md) and [architecture](../../../docs/ARCHITECTURE.md). Check roadmap status and define observable acceptance criteria first. Keep portable region logic in Core and WPF/Win32 effects in App. Add targeted tests and select Windows checks when app behavior changes. Report changed behavior, checks, and unsupported scenarios.
