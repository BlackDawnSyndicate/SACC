# SACC: working notes for Claude

Standalone project: the cyberpunk monorepo's process rules (board, testtube, integrate, build.sh) do **not** apply here. It has its own git repo; the user runs and deploys it themselves.

**Conventions live in [STANDARDS.md](STANDARDS.md)** — the canonical registry of SACC's engineering
and process rules (`S-NNN`). This file links there rather than restating; cite rules by id.

**Global standards:** [../Orientation/GLOBAL_STANDARDS.md](../Orientation/GLOBAL_STANDARDS.md) (`GS-NNN`) apply to SACC and
override any `S-NNN` that contradicts them. Exceptions are recorded in STANDARDS.md. Start a new chat by reading
[../Orientation/README.md](../Orientation/README.md).

- **Layout:** `src/Sacc.Core` (pure logic, unit-tested), `src/Sacc.App` (WPF UI and Win32 input), `tests/Sacc.Core.Tests` (xunit), `data/commands.json` (the command catalog, which is data and not code).
- **Build/test:** `dotnet test tests/Sacc.Core.Tests`, `./build.ps1` for a release zip. Build/release policy: STANDARDS.md S-014..S-016; Debug vs Release: S-015.
- **Clean room:** never decompile or copy from SCUM Admin Helper — S-008, full provenance in the maintainer's private clean-room record.
- **Testing the UI:** sandbox + dry-run + minimized — S-010; "done" ≠ "verified in-game" — S-011.
- **Encoding:** never round-trip source through PS 5.1 `Get-Content`/`Set-Content` — S-013.
- **Command syntax:** keep `confidence` honest — S-012.
- **Other load-bearing rules:** no per-render allocation in `MapView.OnRender` (S-001); optional features never silently no-op (S-002); never write to the game install (S-009); WPF `BasedOn`/`DynamicResource`/context-menu DataContext traps (S-005..S-007).
