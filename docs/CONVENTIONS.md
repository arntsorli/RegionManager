# Conventions

Match the current C# conventions: file-scoped namespaces, nullable reference types and implicit usings. Put platform-neutral decisions in Core and Win32 declarations in NativeMethods. Keep physical screen pixels distinct from monitor-relative fractions and Win32 normal placement coordinates; use names that make units explicit. Keep user-facing controls in Norwegian across the dashboard, tray and startup notice.

Prefer deterministic xUnit tests for geometry/configuration, covering negative display coordinates and region boundaries when applicable. Use [quality checks](QUALITY.md) for OS-specific behavior. No repository-specific formatter or lint gate is configured; avoid unrelated formatting.
