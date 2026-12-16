# SACC standards

**Layer:** project (`S-NNN`). Global standards (`GS-NNN`) in [../Orientation/GLOBAL_STANDARDS.md](../Orientation/GLOBAL_STANDARDS.md)
override anything here. An exception to a GS is recorded in this file with the GS id.

The canonical home for SACC's engineering and process conventions. This is the single place a
rule lives; other docs (CLAUDE.md, the private clean-room record, READMEs, code comments) **link here, they do not
restate** — a rule copied into two places drifts out of sync in one of them. If a convention is
worth enforcing, it gets a number here.

SACC is a solo-maintained standalone app, so this is a flat registry, not a governance pipeline:
one short entry per rule — **Rule / Why / Status** — and a numbered id (`S-NNN`) so other docs and
commit messages can cite it. Status is `active` (in force), `aspirational` (agreed, not yet true
everywhere), or `retired` (kept for the id, no longer applies).

Adding or changing a rule: edit this file directly in the standards-owner chat, bump nothing (the
doc isn't versioned with the app), and update any `S-NNN` citation that the change invalidates.
New ids are allocated sequentially and never reused.

Origin note: several entries are SACC-translations of conventions from the cyberpunk mod stack's
`STANDARDS.md` (cited as `cf. C-NNN`). That stack governs many coupled Lua/redscript/CET mods; most
of its registry is stack-specific and does not transfer. What transfers is noted below; the rest
was deliberately not imported.

---

## A. Code & rendering

### S-001 — No per-render allocation in the map hot path
**Rule:** `MapView.OnRender` (and anything it calls every frame) allocates nothing on the managed
heap per frame: freeze and cache `Brush`/`Pen`/`Typeface`/`FormattedText` once, reuse buffers, and
never build transient collections, strings or closures inside the draw loop. `InvalidateVisual`
can fire many times a second (pan, opacity drag, tile-load continuations), so the draw path is a
true hot path.
**Why:** per-frame garbage stutters the map and spikes GC under exactly the interaction (dragging,
layering) where smoothness matters most. (cf. C-008.)
**Status:** active.

### S-002 — Optional features are visible, never a silent no-op
**Rule:** an optional capability, override or dependency either does something observable or tells
the user why it can't — it never silently does nothing. A setting that has become moot is removed
or disabled with a reason shown, not left as dead UI. Degrade gracefully when a dependency is
absent, and say so.
**Why:** a control that looks live but quietly no-ops (e.g. a minimap map-type override that no
longer feeds the renderer, or Discord sharing with no bot configured) is indistinguishable from a
bug and erodes trust. (cf. C-028 / D-009.)
**Status:** active.

## B. Data & persistence

### S-003 — Persistent append-stores need a cap or a clear path
**Rule:** anything SACC writes that grows without bound (`tracks.csv`, player history, any future
log/sharing cache) must have a defined clearing or capping contract: a size/age cap, an in-app
"clear" action, or both. If you can't say when it gets cleared, don't persist it.
**Why:** unbounded stores silently bloat the profile folder, slow load, and hoard data the user
never agreed to keep (locations are sensitive). (cf. C-016.)
**Status:** active — `sacc.log` rolls at 5 MB keeping one `.old` (FileLog); `tracks.csv` has an in-app
Clear action. Audited 2026-12-02; no uncapped append-store remains.

### S-004 — Fail loud and actionable on missing bundled data
**Rule:** when data SACC needs is missing or unreadable (terrain grid, map-feature overlays, fish
data, water seed, command catalog), surface a clear, actionable message that names what's missing
and what the user can do — don't silently no-op, fake a default, or crash obscurely. A feature that
degrades (map without terrain shading) says so.
**Why:** silent absence looks like the feature is broken; a named cause ("terrain.scgh not found in
data/terrain") is something the user can fix. (cf. C-011.)
**Status:** active.

## C. WPF conventions

### S-005 — Local styles must `BasedOn` the global implicit style
**Rule:** a `Style` defined on a control (or in a local resource dictionary) that targets a type
which also has a global implicit style must set `BasedOn="{StaticResource {x:Type …}}"` (or the
named base), or it silently drops every setter the global style provided.
**Why:** WPF does not merge an explicit style with the implicit one — the local style wins whole.
This has bitten SACC's themed controls before; the symptom is a control that loses its theming for
no visible reason.
**Status:** active.

### S-006 — Runtime theming goes through `DynamicResource` + ThemeManager
**Rule:** colors, brushes and other themeable values are referenced with `DynamicResource` (not
`StaticResource`) so a theme swap at runtime takes effect without reload; new themeable values are
added to the ThemeManager resource sets, not hard-coded.
**Why:** `StaticResource` is resolved once at load and won't follow a theme change, leaving islands
of the old theme.
**Status:** active.

### S-007 — Mind DataContext inheritance in context menus and popups
**Rule:** `ContextMenu` and `Popup` live outside the visual tree, so they do **not** inherit
DataContext from their placement target. Bind their commands/items explicitly (e.g.
`PlacementTarget`, a shared `RelativeSource`, or an injected DataContext) and verify the binding
resolves.
**Why:** a context-menu binding that "should" inherit silently binds to nothing and the item does
nothing — a recurring, easy-to-miss WPF trap.
**Status:** active.

## D. Game safety & clean room

### S-008 — Clean-room provenance is mandatory
**Rule:** never decompile, read, or copy from SCUM Admin Helper's code, UI, strings, assets or data
tables. Everything is reimplemented from the plain-English behaviour spec only, under the two-room
process. Full provenance — what was examined, the interop table, the icons, scum-map.com
permission — lives in the maintainer's private clean-room record; read it before touching anything that
adopts external behaviour, and have the adopting commit say so.
**Why:** SACC's legal and ethical footing is that it is independently written; any direct port
breaks that. (No cyberpunk analog — SACC-specific.)
**Status:** active.

### S-009 — Never write to the game install, deliver a zip
**Rule:** SACC (and any tooling in this repo) never writes into the SCUM game folder or its config.
Output is a zip the user deploys themselves.
**Why:** the user's live game install is theirs; a stray write can corrupt a running session or
their real server config.
**Status:** active.

### S-010 — UI test runs are sandboxed, dry-run, and minimized
**Rule:** any launch of SACC for testing sets `SACC_DATA_DIR` to a throwaway folder seeded with
`{"settings":{"dryRun":true,"processName":"NoSuchGameProcess"}}` and starts the window minimized.
Never launch against the user's real profile.
**Why:** the user plays SCUM live on this machine. A foreground SACC steals their keystrokes, and
their real profile may have Dry run **off**, turning a test Send into a live command to their
server.
**Status:** active.

### S-011 — "Done" is not "verified"; only the user confirms in-game
**Rule:** command-syntax and live-game behaviour can only be verified by the user in-game. Code that
builds and passes tests is "built", not "verified"; say which, and don't claim in-game correctness
Claude can't observe. This is SACC's lightweight TESTBOARD: track what's built-but-unverified.
**Why:** SACC can't see the game. Overstating verification hides real breakage behind a green build.
(cf. the cyberpunk TESTBOARD, C-020 — adopted as a habit, not the agent machinery.)
**Status:** active.

## E. Catalog

### S-012 — Command-catalog `confidence` must stay honest
**Rule:** every change to a `data/commands.json` entry's syntax keeps or adjusts its `confidence`
field truthfully, and conflicting source docs are marked `Conflicting`. Don't raise confidence
without a real source or a user in-game confirmation.
**Why:** `confidence` is the user's only signal of how much to trust an unverified command; inflating
it is worse than leaving it low.
**Status:** active.

## F. Tooling & encoding

### S-013 — Never round-trip source through PowerShell 5.1 Get/Set-Content
**Rule:** do not read-then-write a source file through Windows PowerShell 5.1's
`Get-Content`/`Set-Content` (or `>`/`Out-File` at the default encoding). Use the Edit/Write tools
for source edits.
**Why:** PS 5.1 reads BOM-less UTF-8 as ANSI and writes it back corrupted — an em dash became
"â€”" in 0.2.5. (SACC-specific; no cyberpunk analog.)
**Status:** active.

## G. Build, release & changelog

### S-014 — Framework-dependent zip only, until told otherwise
**Rule:** `./build.ps1` produces the framework-dependent zip into `dist/`. Don't cut self-contained
/ standalone builds (`-SelfContained`) until the user says they're ready for them.
**Why:** standalones are large and premature while the app is still iterating; the user decides when
distribution widens.
**Status:** active.

### S-015 — Smoke-test the `dist/` exe, not `bin/Debug`
**Rule:** `build.ps1` publishes Release into `dist/` and does **not** rebuild `bin/Debug`. Verify
against the `dist/` exe (or run `dotnet build` first); don't assume the Debug build reflects a
release.
**Why:** a stale Debug build can pass while the shipped Release differs.
**Status:** active.

### S-016 — Commit source + version on every build (when asked)
**Rule:** each build bumps `Version` in `Sacc.App.csproj` and, when the user asks to commit, the
source + version bump go in together; `dist/` is gitignored and never committed. Commit messages
end with the required `Co-Authored-By` line; PR descriptions end with the required generated-with
line.
**Why:** keeps every shipped version reproducible from a tagged source state without the binary in
git. (git is run only when asked.)
**Status:** active.

### S-017 — Two-track changelog: dev-granular vs player-voiced
**Rule:** keep development detail (what changed, per version) separate from the player/user-facing
changelog, which is consolidated and written in plain release-note voice (one line per
Added/Fixed/Changed, named specifics kept when collapsing). Strip internal remarks from
user-facing notes.
**Why:** the user reading a release note wants the effect, not the sausage-making; the dev record
wants the detail. (cf. C-015.)
**Status:** aspirational — partly current practice; formalize the split.

## H. Writing & UI text

### S-018 — American English in all user-facing text
**Rule:** write American English in every string the user sees and in docs — UI labels, tooltips,
messages, settings descriptions, README, changelog, commit messages, code comments: color, armor,
behavior, center, license, gray, analyze, canceled. SCUM's own names (items, commands, screen
titles) and third-party names keep their original spelling; so do already-shipped setting keys and
saved ids (renaming one breaks saved profiles — S-003/persistence).
**Why:** one consistent spelling across the app and its docs. (cf. Badlands C-028.)
**Status:** active — full sweep of user-facing text and comments done 2026-12-02. British spelling is
retained only inside protected identifiers (the serialized `Metres` enum value; public/API names like
`MslMetres`, `FeetPerMetre`; the transient `MissionTool.Centre`/`ToolCentre`) per the carve-out above.

### S-019 — Every control describes what it does
**Rule:** every button, toggle, menu item and interactive control carries a short, plain
description of what it does — a WPF `ToolTip` (or inline helper text) in the app's own voice:
"<what it does>", one or two sentences, naming the effect. A control that is disabled says why. No
new interactive control ships without one.
**Why:** an unlabeled control is a guess for the user, and SACC fires real server commands — the
cost of a misunderstood button is high. (cf. Badlands C-027.)
**Status:** aspirational — adopt on touch and for new controls.

### S-020 — Popup menus and separators are themed, never OS-default
**Rule:** `ContextMenu` and `Separator` have explicit `ControlTemplate`s in `App.xaml`, drawn from the
theme brushes (`FieldBrush`, `BorderBrush`, `TextBrush`). Don't rely on the Windows default look for
either, and don't override a menu's background with a hard-coded color. A new popup menu inherits the
implicit style; check it in the running app before calling it done.
**Why:** the default ContextMenu and Separator templates draw white OS-colored gutters and lines that
clash with SACC's dark header and color schemes (seen in the 0.8.84 Settings menu). Regressions come
back silently when a new menu skips the implicit style.
**Status:** adopted (0.8.85).

---

## Not imported from the cyberpunk stack

Two sibling registries were reviewed for this doc: the cyberpunk mod stack's `STANDARDS.md` and
the Badlands Crew family's `STANDARDS.md`. The Badlands doc is itself a translated import of the
cyberpunk principles (stack-specifics stripped, renumbered from C-001) — which is the same move
made here, and good evidence it's the right one.

For the record, so it isn't re-litigated, the following have no SACC counterpart and were left out:

- **Cyberpunk:** redscript/CET/TweakDB conventions (C-001..C-009, C-013, C-022..C-030), GigCore
  cross-mod contracts and the integration graph (§D), BEF/ink net-site shapes, cross-mod API
  publishing (C-010/C-018).
- **Badlands Crew:** everything tied to a multi-mod game-plugin world — the cross-mod API shape and
  soft-link/dependency-cycle rules (C-006..C-009, C-012, C-016), version tiers and Vortex packaging
  (C-003/C-025), the shared-Core platform and UI-kit migration (C-019/C-026), progression/Citadel/
  wagon design rules (C-014/C-015/C-017/C-018/C-020..C-022), Unity/Harmony/IL2CPP specifics (C-029
  method folding, prefix skip/double-run C-030, scaled game time C-032, font-glyph limits C-033),
  and the Debug-Hub cheat-menu convention (C-024).
- **Both:** the heavy DETECT→INTAKE→RATIFY→APPLY→PROPAGATE→ENFORCE governance pipeline (§A) and the
  request-board status machinery. Those exist to coordinate many chats and many coupled mods;
  SACC is one app maintained by one person, so a flat registry with "edit it in the standards chat"
  beats a workstream.
