---
name: write-tests
description: Add focused xUnit coverage for RegionManager Core geometry, layouts and selection.
---

# write tests

Read [quality](../../../docs/QUALITY.md) and inspect the existing tests. Use pure Core inputs, including work-area offsets, shared boundaries, invalid layouts or overlap ties as relevant. Avoid putting Windows hooks in Core tests. Run local validation; for Win32 input, add a reproducible smoke case instead of implying xUnit covers native behavior. Report scenarios and results.
