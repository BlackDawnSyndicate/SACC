# Profiles: server and group presets (plan)

**Status:** planned, not started. Captured 2026-12-11.

**Goal:** make profiles a first-class part of SACC. A profile is a named preset per server or group. The user can save, switch, duplicate and restore them from a dropdown, and never has to rebuild settings by hand.

## Today

- A single `profile.json` in the SACC data folder (`AppPaths.Profile`). It holds everything: connection, hotkeys, minimap, flight, sharing and settings.
- One profile at a time. Changing servers means editing settings by hand.

## What a profile holds

- **Server connection:** process name, server details, the dry-run flag (default on for new profiles).
- **Group sharing:** the group's read bot reference, webhook for the player's own position, and the group name. The identity fields stay per user, not per profile.
- **Minimap and flight settings:** range rings, layers, flight warnings, audio switches, landing areas (`notes/ils-approach-plan.md`).
- **Hotkeys and UI:** keyboard bindings, colour scheme, window layout.

## Structure

- **One file per profile** in a `profiles/` folder under the data root: `profiles/<name>.json`.
- **Active profile id** in a small `active.json`, so the choice survives a restart.
- **Migration:** on first run, the existing `profile.json` becomes a profile named "Default", with nothing lost. The old file is kept until the user has switched once, then removed only on request.

## UI

- A **Profile dropdown** in the header, showing the active profile.
- Actions: **Switch**, **Save** (overwrite the active profile), **Save as new** (copy under a new name), **Duplicate**, **Rename**, **Delete** (never the last profile).
- **Restore** brings back the last saved state of the active profile. **Reset to default** puts back the factory defaults for that profile, after confirmation.
- Unsaved changes are flagged with a marker. Switching profiles with unsaved changes asks to save, discard or cancel.

## Secrets

- Webhook URLs, bot tokens and the Discord OAuth token are secrets. They stay in the profile file on this machine and are **never** included in an export or in any shared landing area or graphic.
- Export produces a copy with secrets removed. Import asks the user to fill them in again.

## Behaviour rules

- Switching profiles does not touch the game. The dry-run default applies to any profile the game process is not already running under.
- A profile switch re-applies its hotkeys and minimap state immediately.
- Profile files are written atomically (write to a temp file, then replace) so a crash can't leave a half-written profile.

## Open questions

- **Export format.** One JSON per profile, or a single bundle for a group to share?
- **Group sharing of profiles.** Should a group admin be able to publish a shared profile template (with secrets removed) that members import?
- **Old profile removal.** Keep the migrated `profile.json` indefinitely, or remove it after the first successful switch?

## Acceptance (later)

- Create two profiles, switch between them, and the minimap, hotkeys and sharing settings change each time.
- Restore returns the last saved state after an unsaved change.
- An export contains no tokens or webhook URLs.
- Unit tests for the store: migration, atomic save, last-profile delete guard, secret stripping on export.
