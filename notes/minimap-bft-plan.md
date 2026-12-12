# Minimap: in-game Discord BFT / JBC-P buildout (plan)

**Status:** planned, not started. Captured 2026-12-11.

**Goal:** turn the position minimap into a shared battlefield picture for a group. Friendly positions and control graphics are shared through the group's Discord channel and drawn on the minimap, so the group can coordinate movement and objectives without talking over each other.

**Interpretation to confirm:** "BFT" is Blue Force Tracking (friendly positions). "JBCP2" is read here as JBC-P, the joint battle command platform's graphics and tracking model. If a different system was meant, say so and this plan changes.

## Starting point (already in SACC)

- **Position sharing (PNUT, 0.8.32–0.8.36):** players post their own position to a Discord channel with a per-group webhook. Each group reads its channel with its own read-only bot. Identity is Discord OAuth plus SteamID64. See `project_sacc_pnut_sharing` (memory).
- **Minimap:** shows shared players and vehicles, with age fade, range rings, flight HUD, time scrubber and watchboxes.
- **Watchboxes and drawn areas:** the Annotate tool draws areas and the map counts players inside them.

## Principle: the group's bot, not a shared one

Keep the per-group bot decision from 2026-12-01. Discord bot tokens can read every channel the bot is in, so one shared bot would let every group read every other group's channel. Isolation depends on each group running its own bot. The mediator option (a small service that holds the token) stays deferred.

## Phases

**Phase 1: friendly picture (BFT-lite).** No new transport.
- Show each group member as a labelled friendly marker: callsign, role (pilot, ground, support), and status (moving, stationary, in vehicle).
- A structured, fixed-format message in the channel: `BFT v1 | callsign | role | status | x | y | z | time`. Parse only messages of that format; ignore the rest of the channel.
- Stale markers fade as they do now. Clicking a marker shows its details.

**Phase 2: control graphics (JBC-P-style).**
- Shared points, lines and areas: a checkpoint, a route, a landing area (see `notes/ils-approach-plan.md`), or a restricted zone.
- Each graphic has an ID, an owner, a type and coordinates, and can be updated or removed by its owner only.
- Posted as `GFX v1 | id | owner | type | ... ` messages. Players can hide any group's graphics or any type.

**Phase 3: tasking and acknowledgement.**
- A task (for example "secure the compound") with an assignee and an acknowledgement reply from that player.
- Tasks show on the minimap until acknowledged, completed or cancelled.

**Phase 4: in-game overlay.** Only if the Phases 1–3 workflow is in use and the group asks for it. The minimap is the overlay for now.

## Safety and privacy rules

- **Post-only webhook for each player's own position**, as now. The read bot stays read-only.
- **No tokens in shared messages.** Landing areas and graphics carry coordinates and names only.
- **Owner-only edits.** A graphic or task can only be changed by the message's author, checked by Discord user ID.
- **Parse strictly.** Malformed or foreign-format messages are ignored, never executed or displayed as commands.
- **Stale and spoofed data.** Show the sender's Discord name and SteamID; the existing identity ledger flags collisions.

## Dependencies and open questions

- **Discord rate limits.** A position every few seconds per player is fine for a small group. Set a minimum post interval and batch graphics.
- **Group size.** Confirm the expected group size before choosing the polling interval.
- **Ownership of graphics after a player leaves.** Keep them until removed by an admin, or expire them after a set time?
- **Which phase first.** Phase 1 is the smallest useful step and reuses the PNUT channel.

## Acceptance (later)

- Phase 1: three players in one group see each other's markers update within the polling interval, and stale markers fade.
- Phase 2: a graphic posted by one player appears for the others and can only be edited by its author.
- Verified against live Discord with a real group (S-011). Not verified yet.
