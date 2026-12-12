# Flight mode: ILS / IANS approach (plan)

**Status:** future plan, not started. Captured 2026-12-10.

**Goal:** extend Flight mode (Settings → Position minimap; Alt+P) with an instrument approach aid.

1. **Pick two points.** The user chooses a nav point (the waypoint the approach is flown from) and a touchdown point on the minimap. The minimap draws the nav point as a waypoint, and a long extended centreline through the nav point and touchdown, extended well beyond the nav point so it can be seen from a distance. The centreline is the guidance line: it tells the pilot which direction to turn and when to turn toward it, instead of flying straight at the nav point and turning sharply at the last moment.

Guidance on the centreline:
- **Cross-track offset.** Distance from the aircraft to the centreline and which side it is on (left or right), updated as you move.
- **Turn cue.** A distance or time to the point where a turn onto the centreline should start, based on current ground speed and course. Called out before the turn point, not at it.
- **Intercept warning.** A callout when the aircraft is on a course that won't reach the centreline in time for a normal turn.
2. **Glideslope from terrain.** Read ground height along the line from the nav point to the touchdown point using the bundled height grid (`data/terrain/*.scgh`). Calculate the glideslope from the touchdown elevation and a glideslope angle (default 3°, configurable), giving the target height at each distance from touchdown.
3. **Callouts.** Compares the aircraft's height above the glideslope and calls "high" or "low". Built on the existing Flight mode callout path (`FlightAudio`).

## Existing pieces to reuse

- `src/Sacc.Core/FlightDynamics.cs`: derives airspeed, vertical speed and course from two timestamped position fixes.
- `src/Sacc.App/Infrastructure/FlightAudio.cs`: callout playback, per-callout on/off switches, custom `.wav` override in the "flight" folder.
- `src/Sacc.App/MinimapWindow.xaml.cs`: the flight HUD and the minimap drawing code.
- `src/Sacc.Core/Units.cs`: feet/km-h conversions (Flight mode reads altitude in feet).
- `data/terrain/*.scgh` (the bundled height grid): gives ground height at a point, so a runway threshold elevation can come from the grid.

## Decisions

- **Turn cue uses a standard turn rate** (the standard 3°/s rate turn) for now. A bank-angle setting can come later if the turn point turns out to be wrong for the aircraft.
- **Primary indication for unskilled pilots:** the extended centreline plus an **intercept heading** cue, the course to fly to reach the centreline. It is drawn prominently on the minimap, and it is the main thing the pilot is told to follow. The cross-track offset and turn cue are secondary readouts.

## Open questions (decide before building)

- **Point picking.** Pick nav and touchdown on the map (and whether to save them as named entries in the profile).
- **Terrain sampling.** Sample the height grid along the line at a fixed step. Decide how to handle points with no grid data (the grid is bundled only if `terrain.scgh` is present; otherwise the feature is off, per S-002).
- **Glideslope reference.** Height above the touchdown elevation versus height above the terrain under the aircraft.
- **Callout rules.** Thresholds for "high" and "low" (for example ±1 dot), whether to call only on a change of state, and a minimum interval between callouts so they don't repeat.
- **Update rate.** Several times a second for the readout; callouts only on state change.
- **Coordinate frame.** Positions are world centimetres. Confirm the vertical axis and the runway heading convention against a known position.
- **No roll data.** SCUM's position copy has no bank, so the heading line and the glideslope are based on position and course only, not on attitude.

## Acceptance (later)

- Runway selection draws the waypoint and heading line on the minimap.
- The glideslope value matches a hand calculation at three distances.
- High/low callouts fire on state change only and stay silent on the ground.
- Verified in game (S-011): "done" here does not mean verified in game.

---

## Revision: split the terrain warning (planned, not built)

Today's behaviour, for reference: `FlightAlarms.Evaluate` fires **Terrain** when AGL is below a set height (default 60 m) and the aircraft is not climbing. It plays `warble → terrain → pull up`. That's a low-height alert, not a terrain-collision warning.

**Change: two separate alerts.**

1. **Altitude (low height).** The current rule, renamed. Fires when AGL is below the set height and not climbing. Callout: "altitude". Keeps its on/off switch and its height setting.
2. **Terrain / pull up (predictive).** Uses what the aircraft already has: vertical speed, ground speed and course, current AGL, and terrain heights from the grid. It projects the flight path forward over a look-ahead time (default about 10 s, configurable) and samples the ground height at each projected point. It fires "terrain / pull up" when the projected altitude drops below the ground plus a clearance margin before the look-ahead ends.
   - Time to impact is the cue for the callout: "pull up" is said earlier when time-to-impact is short.
   - Stays silent on the ground and during a landing flare (reuse the existing landing inhibit).
   - Where the grid has no data along the path, the predictive warning stays silent rather than guessing (S-002).

**Decisions (settled 2026-12-10)**

- **Audio file names.** No one uses custom sounds yet, so there's no fallback. The altitude alert uses a new `altitude.wav`. `terrain.wav` now belongs to the predictive terrain / pull up warning.
- **Look-ahead and clearance.** About 10 s look-ahead, 30 m clearance margin, both configurable. Approved.
- **Approach interaction.** While the aircraft is on the glideslope, the predictive terrain warning is suppressed. When the aircraft is off the glideslope, the approach aid calls "high" or "low" instead. The predictive warning returns when the approach aid is off or the aircraft leaves the approach.

---

## Landing area setup tool (planned, not built)

The point picking deferred from 0.8.77 becomes a setup tool. It defines a named **landing area** that the approach aid then uses. Nothing here changes the callout logic already built and tested (`Glideslope`, `Centreline`, `TurnCue` in `src/Sacc.Core/Approach.cs`).

**What a landing area holds**
- **Name**, for example "Compound strip" or "Rooftop pad".
- **Touchdown point** (world X/Y) picked on the minimap.
- **Nav point** (world X/Y) picked on the minimap. The approach course is derived from nav to touchdown; it isn't entered by hand.
- **Touchdown elevation.** Read from the bundled height grid at the touchdown point. A manual override is available for when the grid is missing or wrong.
- **Glideslope angle**, default 3°, plus the on-slope band (default ±15 m).
- **Extended centreline length**, how far past the nav point the centreline is drawn.

**Setup flow**
1. Open the tool from Settings → Position minimap → Landing areas.
2. Click the touchdown point on the minimap, then the nav point. Both snap to the grid cell centre.
3. The tool checks the grid along the nav-to-touchdown line. Any gap is shown as a warning, and the approach aid stays off for that area until the gap is covered or overridden (S-002: never silently guess).
4. A preview draws the glideslope profile: target height against distance from touchdown, plus the centreline and the intercept course from a sample position.
5. Save. Areas are stored in the profile (see `notes/profiles-plan.md`).

**Using an area**
- A dropdown on the Flight tab picks the active landing area. "None" turns the approach aid off.
- While an area is active, the glideslope callouts ("high" / "low") and the centreline cues are on, and the predictive terrain warning is suppressed while on the glideslope, per the decisions above.

**Open questions**
- **Coordinate check.** Confirm the touchdown and nav convention against a known runway-like spot in game before trusting the heading line (see the coordinate frame question above).
- **Snapping.** Snap to the grid cell centre (about 1 m), or leave the picked point as is?
- **Sharing.** Should landing areas be shareable with the group (for example in the Discord BFT channel, see `notes/minimap-bft-plan.md`)? If yes, they carry coordinates only, never a webhook or token.

**Acceptance (later)**
- A picked area's glideslope matches a hand calculation at three distances.
- The setup tool warns on any grid gap along the line.
- Verified in game (S-011).
