# SACC development changelog

Per-build development log for SACC — the granular record of what changed in each version, dev builds included. Newest first.

This is the dev track. The consolidated, player-facing history (one entry per public release) is in [CHANGELOG.md](CHANGELOG.md). Record each build's changes here; when a public release is cut, its entries since the previous public release are consolidated into a single entry in CHANGELOG.md.

Versions up to 0.4.41 are reconstructed from each release's own notes. The 0.4.42–0.7.3 run was recorded as one batch, so a few middle versions are grouped as closely as the record allows.

## 0.8.109

Added a viewshed to the LOS tab — shade everywhere a single observer can see. Turn on the viewshed tool, click a spot, and SACC sweeps sightlines all around and tints the ground that's in view out to a radius you set, leaving the ground behind ridges and hills in shadow. It uses the same observer height and curvature setting as the line-of-sight tool, and needs a terrain grid loaded.

## 0.8.108

Fixed a crash on startup introduced in 0.8.107 — the new LOS tab used a style it couldn't reach, so SACC failed to open. The line-of-sight tool now loads normally.

## 0.8.107

Added a line-of-sight tool (new LOS tab on the map). Turn it on, click the observer's spot and then the target, and SACC traces the ground between them and tells you whether the view is clear or terrain blocks it — drawing the sight line green, turning red past the first ridge that gets in the way, with an X where it's blocked. Set each end's height (eye level by default), and optionally account for Earth's curvature on long shots. It needs a terrain grid loaded, and now reads terrain heights with smooth interpolation between samples instead of snapping to the nearest, so heights and the sight line are sharper.

## 0.8.106

Added pattern-of-life alerts (Watchbox tab). SACC learns each player's usual hours and usual area from its recorded history, and with "Flag unusual activity" turned on it warns you when one breaks pattern — on at an hour that's odd for them, or turning up far from where they normally are. Breaks surface exactly like a watchbox: a notice flashes on the map, with the same optional chime, and a running list of recent ones sits under your watchboxes. It only speaks up once a player has enough history to judge against, and flags each break once rather than nagging every read.

## 0.8.105

Added association analysis — a new Links tab (next to Effects) that works out which players keep turning up together. Turn on "Analyse associations" and SACC scores every pair of players it's seen within about 50 metres of each other across its player reads; the more reads they share a spot, the stronger the link. Select a player to see just their known associates, or Show all for the whole web. Each link shows how often they were near each other (e.g. "near in 12 of 15 reads"). Like the heatmap, it's built entirely from SACC's own recorded sightings, so it gets richer the longer you run.

## 0.8.104

Added a player presence heatmap to the map. Turn on Heatmap (next to the player layer toggles) to shade where players have actually been, built from SACC's own recorded sightings — denser areas glow hotter. Select a player and it's just their haunts; with none selected it's everyone. Pick how far back it looks: last 24 hours, last 7 days, or all recorded history.

## 0.8.103

Added a choice of attitude source for the flight HUD (Flight mode settings). The orientation SCUM copies is your camera, not the aircraft — so in third person the horizon stayed level no matter how you banked. Leave "Estimate attitude from motion" off to keep the real camera attitude (exact in first person), or turn it on to estimate pitch, bank and heading from your movement instead, so the horizon works in any view (approximate, but it banks in third person too).

## 0.8.102

The flight-mode heading (HDG) now reads where your nose is actually pointing, taken from the orientation in SCUM's copied position, instead of your direction of travel. When you're crabbing or drifting the two differ, and HDG now shows the true heading. Without orientation in a copy it falls back to course over ground as before. (The minimap still rotates to your direction of travel.)

## 0.8.101

The flight-mode attitude indicator now shows your real bank and pitch, read from the orientation that SCUM includes in each copied position — so the horizon rolls when you bank and pitches to your actual nose attitude, not just a climb/dive angle with the wings always level. If a position arrives without orientation (an older manual paste), it falls back to the flight-path pitch and keeps the wings level as before.

## 0.8.100

Fixed auto-refresh doing nothing after Autobind: it was choosing Pause, which Windows can't send as a synthetic keypress (its code collides with NumLock), so your manual Pause worked but the timer's didn't. Autobind now prefers keys SACC can actually press — ScrollLock first, then free function keys — and skips Pause. If your copy-location is still on a key SACC can't press (like Pause), auto-refresh now says so instead of silently doing nothing; manual presses keep working. Editing-cluster keys (Insert, Home, End, …) now press correctly too.

## 0.8.99

Auto-refresh now presses whatever key you've set for SCUM's copy-location, read straight from your Input.ini instead of assuming Ctrl+C. Rebind copy-location in SCUM to a spare key (one with no Ctrl), and the minimap's auto-refresh follows it — so it no longer injects Ctrl mid-game, where it could collide with crouch/prone.
Added an "Autobind copy key" button (Minimap settings) for first-time setup: it picks a safe, unused key — one that isn't already a game control and won't form a dangerous combo like Alt+F4 — and writes it into SCUM's copy-location bind for you, after backing up Input.ini. Close SCUM first (it rewrites that file on exit) and restart it after. If every suggested key is already taken, it tells you and asks you to free one in SCUM yourself.

## 0.8.98

Teleporting a player from the map is now confirmed for you. Each map teleport is logged on a new Effects tab and checked against your next player read — it reports "confirmed" once that player shows up at the mark, "not where expected" if they don't, or leaves it unconfirmed if no read arrives in time. Re-read players (or just wait) to assess; dry runs and teleporting yourself aren't logged.
Renamed the map's area-alert tab from "Watch" to "Watchbox", so it no longer clashes with the identity Watch tab.

## 0.8.97

Added a Diagnose button to Location sharing, next to Test connection. It posts a visible "ping" through your webhook so you can confirm in Discord that posting reaches the channel — and warns if the webhook actually posts to a different channel than your Channel id — then reads the channel with your bot token and reports how many recent messages and location pings from how many players it can see. It tells you at a glance whether posting, reading, or both are set up right (and a failed read says whether it's a wrong token, an uninvited bot, or a wrong channel id).

## 0.8.96

A predictive terrain warning on its own commands "pull up" again (restored from 0.8.95). Pull up now sounds when terrain is active, or when both too-low (altitude) and high sink rate are — so terrain alone, or any two-hazard pair, triggers it. A stall still suppresses it.

## 0.8.95

The flight-mode "pull up" callout now sounds whenever any two of the three hazards — too low (altitude), predictive terrain, and high sink rate — are active together: terrain+sink rate, altitude+sink rate, or terrain+altitude. A single hazard on its own stays an advisory (its own callout) rather than a pull-up. Note this also means a predictive terrain warning on its own no longer commands "pull up" — it now needs a second hazard, like it already did for the others.

## 0.8.94

SACC now starts on PNUT only: the navigation and location-sharing view, without the admin tools. The first-time setup asks "Are you a server admin?". Admins get the full SACC; everyone else stays on PNUT. The PNUT checkbox in the header switches between them at any time.

New players broadcast "Roaming" as their status until they change it.

## 0.8.93

SACC checks for updates itself. When it starts, it looks for a newer release on GitHub and asks before downloading one. Help → Check for updates runs the check on demand.

Each build now has a fingerprint. Help → About SACC shows this build's version and its build hash, and each release page lists the hash of SACC.exe and of the zip. Compare them to confirm your copy is the published one.

Location sharing broadcasts your version and build hash along with your position. By default SACC hides players whose broadcast has no valid version and hash, and the status line says how many it hid. Settings → Location sharing has a switch to show them.

Saved PNUT servers work like saved sessions. Each one has a nickname, a channel, a webhook, an optional bot token and your character name. The built-in Blood, Sweat, & Tears server is always there. Your existing connection became one saved server, so nothing changed for you.

Location sharing and broadcasting are on by default. On first launch SACC asks whether to keep sharing on, and which server to use. Nothing is posted until you answer.

## 0.8.92

Shapes on the Annotate tab can be locked. Each shape has a Lock button in the Shapes list. A locked shape stays where it is: you can still select it, rename it, and recolor it, but it can't be reshaped, moved, or deleted until you unlock it.

The "Unexpected error" popup that appeared when another program held the clipboard is fixed. SACC now waits longer for the clipboard to free up, and if it still can't write, it tells you to close the clipboard tool and try again.

## 0.8.91

The fishing guide has its own window now: Tools → Fishing Guidebook. It holds the time-of-day slider, the species list, and a map of the sea and rivers with the fish overlay, so you can keep it open beside the main map. The Fishing tab is gone from the Map panel. The sea and the freshwater rivers and lakes are separate layers in the Overlays list, so you can show or hide each one on the main map. The Help menu opens the manual, changelog, readme, and the Helper privacy and terms documents.

## 0.8.90

The "pull up" callout now follows one rule. It sounds when you are not stalled and either the terrain warning is active, or both sink rate and altitude are active. A stall always suppresses it. Sink rate on its own no longer says "pull up." The terrain callout still sounds during a stall; only "pull up" is held back.

## 0.8.89

The flight warnings can now be tuned like a radar altimeter. TacHUD has two new settings for the terrain warning: how far ahead along your flight path the ground is checked (1–60 seconds), and how much height the path must keep above the ground (0–1000 ft). Set the clearance to 0 to warn only on contact.

## 0.8.88

The terrain grid ships with SACC again. The build had only a placeholder, so the altitude and terrain callouts had no ground height to work with.

## 0.8.87

The altitude alert's hint now describes the altitude callout. The altitude and terrain callouts need a terrain grid. When none is loaded, TacHUD now says so, with where to load one, instead of staying silent.

## 0.8.86

The base map layers and overlays list on the Map tab now follows the color scheme. Their rows were stuck on a dark fill, so the labels were hard to read.

## 0.8.85

The header's Settings menu had white strips and lines that didn't match the rest of the app. The popup menus now follow the color scheme, and the Developer settings item shows a tick when it's on.

## 0.8.84

There's a new Settings menu at the right end of the header. It lists the setting categories (Location sharing, Admin self). Picking one opens the Settings window on that tab, and you can move between tabs from there. The Settings tab is gone from the main window.

There's also a "Developer settings" switch in that menu. Turn it on to show the Developer Options button in the header; it stays hidden otherwise.

## 0.8.83

There's a new TacHUD tab, right after Map. It's the home for the position minimap, its flight HUD and hotkeys, range rings, and the height and distance units. Anyone can use it, not just admins. These controls moved off the Settings tab.

## 0.8.82

The Actions buttons (Save settings, Edit command catalog, Reload catalog, Open data folder, Open icons folder, Reload icons, Restart as administrator) moved from Settings into Developer Options, on their own Actions tab.

## 0.8.81

Sending behavior and Spawning now live in Developer Options too, as their own Sending and Spawning tabs, instead of cards on the Settings tab.

## 0.8.80

The Connection & timing settings (your SteamID64, game process name, open-chat key, and the delays) now live in Developer Options, on the Options tab, instead of the Settings tab.

## 0.8.79

Developer Options is now a button in the top bar that opens its own window, with two tabs. Options holds Dry run and the input mode (Typed or Paste). Console holds the command console, moved out of the main window's tab strip.

You can now define your own console commands. Press New custom command in the Console tab and write the chat line with {name} placeholders, for example #SpawnZombie {enemytype} {quantity} Location "{targetcoords}". Each placeholder becomes a parameter you fill in when you send it, and you choose its type. Custom commands show up under Custom in the command list, and you can edit or delete them there. A placeholder can also fill itself in: "My location" uses your last Ctrl+C position, and "Target" uses whichever you picked last, a vehicle, a player, or a map point. So a line like #Teleport {mycoords} {targetcoords} needs nothing typed.

## 0.8.78

The tabs are back. Kits, Spawner, Missions, Macros, Console, Log and Settings open as tabs next to the Map again, and the Tools and View menus are gone. Panels stay panels and pop-out windows stay windows: the player details and player database still open as their own windows. A new Developer Options menu holds Dry run and Input mode. Dry run is off and Typed is the default for new profiles; existing profiles keep the settings they already have.

## 0.8.77

Flight mode's warnings are split into two. The low-height warning is now an "altitude" callout: it sounds when you're below the set height above ground and not climbing. The "terrain / pull up" warning is now predictive: SACC projects your flight path over the next ten seconds, using your speed, course, climb or sink rate and the terrain heights, and warns if you'd come within 30 m of the ground. It stays silent where the height data is missing. Each has its own on/off switch under the flight warning sounds. (Custom sounds: drop an altitude.wav into the "flight" folder to replace the new callout.)

Groundwork for an approach aid: the glideslope, the extended centreline's cross-track offset and intercept course, and the standard-rate turn cue are built and tested. Picking the nav and touchdown points on the minimap is not in this version yet.

## 0.8.76

Added watchboxes: arm one of your drawn areas on the new Watch tab and SACC alerts you when an online player enters or leaves it — a banner flashes on the map and a chime plays (toggleable). Pick enter, leave, or both per area, enable/disable each one, and they save with your profile. Arming an area doesn't fire for players already standing in it. (Updates on each player refresh.)

## 0.8.75

Your drawn areas now count the players inside them: each area in the Annotate list shows an "N in" badge for how many online players are standing in it right now, and selecting an area rings those players on the map so you can see at a glance who's in a zone. Updates as players refresh. (First piece of area targeting.)

## 0.8.74

Added a time scrubber under the map: flip it to History and a slider lets you scrub back through everything SACC has recorded, watching players, vehicles, flags and shared pings jump to where they were at any past moment. A play button sweeps the whole span as a replay, and older positions fade the further back they are from the point you're looking at. Flip it back to Live for the latest reads as before. (Builds on the stale-fade from 0.8.72; the slider is disabled until there's enough recorded history to scrub.)

## 0.8.73

Added an "Admin self (cheats)" settings card with three self-targeting toggles — God mode (#SetGodMode), Invincible (#SetImmortality, full damage immunity), and Infinite ammo (#SetInfiniteAmmo) — each as an on/off box that sends true/false to the game, plus a bindable global hotkey (unbound by default) so you can flip each one from inside SCUM. Note: most servers need elevated/dev access for these, so they may report "Not authorized" on a plain-admin account.

## 0.8.72

Player and friend markers on the map now fade as their positions go stale — bright for the first few minutes after a read, dimming to a quarter-strength by an hour old, so a fresh sighting stands out from an old one at a glance. A new "Fade stale" checkbox next to the player toggles on the Map tab turns it off. (First piece of the map's new sense of time.)

## 0.8.71

Added a Knock out button to the player Moderation panel — knocks the selected player unconscious for the number of seconds in the box next to it (30 by default), using the game's #Knockout command.

## 0.8.70

The minimap's range rings are now colour-coded by distance: green for the ring closest to you, fading through amber to red for the outer rings, so you can read your distance bands at a glance.

## 0.8.69

Fixed a crash on startup ("No matching constructor found on type 'System.String'") introduced with the colour pickers — the app now opens normally. The blank "default colour" entry in the Annotate and Bookmarks colour lists works again.

## 0.8.68

The water editor and the new annotations tool now share one map-editing engine under the hood — drawing, dragging vertices, moving and undo/redo behave identically in both, and the water overlay is now the same kind of shape layer as your annotations. No change to how either tool is used; your saved water overlay and annotations load as before. (Groundwork for treating water as just another kind of annotation.)

## 0.8.67

Added a new Annotate tab on the Map that lets you draw your own areas and paths on the map and mark them up. Trace a filled area or a path by clicking, give each one a label and a colour, and drag its vertices to reshape it (drag a midpoint dot to add a point, right-click a vertex to delete it, drag the shape to move it whole) — the same handles the water editor uses. Undo/redo with the buttons or Ctrl+Z/Ctrl+Y. Your annotations save with your profile and show in every edition.
Added an Annotations overlay to the Overlays list, with its own show/hide toggle and opacity slider.

## 0.8.66

You can now reorder your saved containers by dragging them up or down the list on Spawner → Container. The new order is saved. Clicking to load, double-clicking to spawn and the ✕ remove button all still work.

## 0.8.65

You can now name a saved container. There's a Name box next to ☆ Save on Spawner → Container; the saved list shows the name (or the item list, as before, when you leave it blank). To rename or edit a saved container, click it to load it, change the name or items, and press Save — with one selected, Save updates it in place instead of adding a copy.

## 0.8.64

The Spawn button on the Items tab now spawns the item you've highlighted in the list — no need to add it to the spawn list and Spawn all just to get one item. (With nothing highlighted it still spawns whatever code you've typed in the box; the list's double-click / Enter still build the spawn list for batches.)
The Container builder's two boxes — the container code and the "filled with" contents — now autocomplete from the item list as you type, the same as the Items search: type any part of a code, press Down to pick a suggestion. The contents box suggests on the code you're currently typing, so you can add several in a row.

## 0.8.63

Added a colour to saved locations, so a bookmark can double as an annotation marker on the map. Pick a colour (red, cyan, yellow and more) in the Colour column on the Bookmarks tab, or leave it blank for the usual orange pin — the map pin takes that colour.
Added an opacity slider to the Saved locations overlay in the Overlays list, so you can fade your pins back like the other overlays.

## 0.8.62

Added ▲▼ buttons to the Overlays list so you can change which area overlay draws on top. Reorder water, threat zones, hunting areas, patrol paths and island place names freely — put water under the threat zones, or the place names above everything — and the order is remembered. The marker overlays (flags, vehicles, tracks, saved locations) stay above the area overlays as before.

## 0.8.61

Gave the minimap hotkeys sensible defaults and added two more: Alt+P toggles flight mode (piloting), Alt+O toggles auto Ctrl+C, and the + / − keys zoom the minimap in and out a level. Zoom changes show live while the minimap is on screen. Rebind or clear any of them in Settings as before. (If you already set these hotkeys by hand they're left as you had them — the defaults only fill in unbound ones.)

## 0.8.60

Changed the Map tab's overlay toggles into one unified "Overlays" list, bringing them in line with the base-map layers above: flags, vehicles, player tracks, saved locations, threat zones, hunting areas, patrol paths, island place names and water now sit together with a tooltip explaining each.
Added a per-overlay opacity slider to the area overlays — threat zones, hunting areas, patrol paths, place names, water and the player-tracks layer — so you can fade a busy overlay back instead of only turning it fully on or off. Each overlay remembers its own fade, and the toggles themselves work exactly as before.

## 0.8.59

Added bindable hotkeys for the position minimap: set a global shortcut in Settings to toggle Flight mode on/off and another to toggle auto Ctrl+C (position auto-updating). They work even while SCUM is the focused window, so you can flip either without alt-tabbing. Click the box, press your combo (Esc or Clear to unbind); pick keys the game doesn't use, since a bound hotkey is captured system-wide. Turning either on also switches the minimap on, and if a combo is already claimed by another app SACC tells you instead of failing silently.

## 0.8.58

Added status tags to location sharing: a Settings dropdown with presets — MAYDAY! and Need a Ride — that broadcast with your position and change how your marker looks to friends (a red alert marker for Mayday, amber for Need a Ride), with the tag text always shown on the map. Picking a preset fills in your status message too; "None" leaves your own custom message.
Added a configurable update frequency: set how often SACC posts your position and polls for friends' in Settings. Your own webhook can go as fast as every 5 seconds; the shared built-in webhook is floored higher (so a whole crew fits Discord's rate limit). SACC now also backs off cleanly if Discord rate-limits it, keeping your friends' last dots on the map instead of erroring.
Added gentle alert chimes for sharing events — a friend's pin coming online or going offline, a suspected imposter being flagged, and someone raising Mayday / Need a Ride. Mute any of them (or all) in Settings, or drop your own WAVs (online / offline / imposter / mayday / needride) into the "events" folder to use your own.

## 0.8.57

Added a broadcast status message to location sharing: set a short note (up to 144 characters) in Settings and it travels with your position. Friends see your full message when they click your marker; with "Show friends' message flags on the map" turned on, everyone's status shows as a flag on the map, trimmed to a 12-character preview.

## 0.8.56

Added a map notice for departures: when a friend stops sharing, a short banner now appears on the Map ("X has stopped location sharing", "X has closed the client", or "X has timed out") and fades on its own, instead of only showing in the sharing panel.

## 0.8.55

Added a final "last broadcast" to location sharing: when you stop sharing you post one last update so your friends see why your marker went away — "X has stopped location sharing" when you turn it off, or "X has closed the client" when you quit SACC. If someone just drops off with no final update, watchers now show "X has timed out" instead of leaving a stale marker guessing. The notice shows in the sharing panel's status line.

## 0.8.54

Added individual on/off switches for each Flight mode callout (terrain, sink rate, stall), under the master "Play flight warning sounds" toggle — mute just the ones you don't want.
Added a landing inhibit: when you slow to a stop or drop below a set height above ground (default 50 ft, configurable), all warnings go quiet — you're probably landing, not in trouble. Above that height they work as before.

## 0.8.53

Changed Flight mode's terrain warning so it stays quiet while you're climbing: the "terrain / pull up" callout no longer sounds when you're gaining height, only when level or descending toward the ground. Sink-rate and stall warnings are unaffected.

## 0.8.52

Added a sink-rate warning to Flight mode: a "sink rate / pull up" callout when you're descending faster than a set rate while airborne (default 1,000 ft/min, configurable; 0 turns it off). The flight HUD now also shows a vertical-speed readout (feet per minute, + climbing / − descending).
Changed Flight mode's altitudes to read in feet: the MSL/AGL dials and the terrain warning are now in feet (aviation units), independent of the app's height-unit setting. Speeds stay in km/h.
Changed warnings so that when more than one fires at once — terrain, sink rate and stall — they are all announced in turn instead of one masking the others.
Changed the default thresholds: stall warning now 90 km/h (more time to react) and terrain warning 200 ft.
Changed the built-in callout voice to a slower British female voice, and added a "sink rate" callout. You can still drop your own warble.wav / terrain.wav / pullup.wav / sinkrate.wav / stall.wav into the "flight" folder to use your own.

## 0.8.51

SACC now quietly keeps a history of everything it observes — players, vehicles and flags from your #List reads, and shared locations including your own — in an observations file alongside its other data. Nothing changes on screen yet; this is the groundwork for upcoming map history, heat maps and pattern-of-life, and it starts building that history from the moment you run this build.

## 0.8.50

Changed the built-in Flight mode voice callouts (terrain / pull up / stall) to a clear female voice. These are generated by SACC itself, so you can still drop your own warble.wav / terrain.wav / pullup.wav / stall.wav into the "flight" folder to use your own.

## 0.8.49

Added a Flight mode to the position minimap (Settings → Position minimap). It turns the minimap into a flight HUD: MSL and AGL altitude dials, airspeed and ground speed in km/h (derived from your position as it updates — works best with Auto Ctrl+C on), and a flight-path attitude indicator showing climb/dive and heading. Note the attitude indicator keeps its wings level: SCUM's position copy carries no roll/bank, so this reads out your flight path, not a true gyro horizon.
Added terrain and stall audio warnings in Flight mode: a "woop woop / terrain / pull up" callout when you drop below a set height above ground, and a stall callout below a set airspeed (defaults: 60 m, 65 km/h — both configurable). Warnings stay silent while you're on the ground. Drop your own warble.wav / terrain.wav / pullup.wav / stall.wav into SACC's "flight" folder to replace the built-in callouts, or turn the sounds off entirely.

## 0.8.48

The command palette (Ctrl+K) now jumps straight to a panel inside a view, not just the view. Type "fishing" to land on the Map's Fishing tab, "players" for the online-players bar, "containers" for the Spawner's Containers tab, and so on — it switches to the right view, reveals the panel if it was collapsed, and selects the tab for you.

## 0.8.47

Reorganized the Settings tab into cards — one tidy block per topic (Connection & timing, Sending behavior, Spawning, Position minimap, Range rings, Units, Actions, and Location sharing) instead of two long columns. The cards reflow to fit your window width, so Settings is easier to scan and find things in.

## 0.8.46

Added subtle depth and motion: menus, tooltips, and dropdowns now cast a soft shadow so they read as floating above the window, and buttons give a small press-in cue when clicked. Buttons and toggles now show an accent outline when focused by keyboard, so Tab and arrow navigation is easy to follow. All of it respects the Windows "Show animations" setting — turn animations off and the motion collapses to instant.

## 0.8.45

Added a command palette: press Ctrl+K (or the Search button in the header) to jump straight to any view, catalog command, or saved location. Type to filter, arrow keys to move, Enter to open, Esc to close; your recent picks come back first. Commands open in the Console ready for you to review — nothing is sent automatically.

## 0.8.44

Added a High Contrast color scheme to the theme picker, for maximum legibility.
Changed danger and success text to adapt to the active theme — brighter on dark schemes, deeper on light ones — so warnings and confirmations stay readable in every theme.

## 0.8.43

Reorganised the PNUT-SACC manual into clear sections: first-time setup (how PNUT-SACC and full SACC relate, install, and getting yourself on the map), the player features both modes share, what admin mode adds, the one-time Discord setup for a group, troubleshooting, and a guide to the other bundled docs.

## 0.8.42

Added a "Keep pings for (s)" setting for location sharing: choose how long a friend's last position stays on your map. Set it low to make friends "pulse" (their dot appears on each update and fades between), or 0 to keep each friend's last dot until a newer one replaces it. Default stays 5 minutes. A note in the panel and the manual spells out that shared locations are where a friend was when they pinged, not a live feed — not suited to real-time tactical awareness.

## 0.8.41

Added a PNUT-SACC player manual (PNUT-SACC-Manual.md) to the download: player mode, the Ctrl+C position minimap and range rings, and how to set up Discord location sharing — including inviting the SACC Helper bot and the difference between your Discord server and the SCUM server you play on.
Added the SACC Helper bot's Terms of Service and Privacy Policy to the download (the bot collects nothing; the terms are "don't be a dick").

## 0.8.40

Added toggleable range rings on the minimap: concentric distance rings centred on your position, labelled in metres. Set the step between rings and then either the outer range they reach or a fixed number of rings — the other is worked out for you. Capped at 100 rings, with a warning if you ask for more. Turn it on under Settings → Position minimap.

## 0.8.39

Baked the official SACC read bot into release builds, so the built-in location-sharing bot now works out of the box: leave "Use my own Discord bot" off and you only need the channel id and webhook your server owner gives you. Server owners still invite the bot to their locations channel with View Channel + Read Message History only — see SHARING.md.

## 0.8.38

Changed location sharing to offer two read bots: the built-in SACC bot (the default — your server owner invites it to just the locations channel, and players paste nothing) or your own bot, chosen with a new "Use my own Discord bot" switch under Settings → Location sharing → Connection. Running your own bot is recommended for PvP or shared servers, because the built-in bot's token is shared by every copy of SACC and so can read any channel it's been added to — the panel now says this, and a new SHARING.md walks server owners through both setups. Posting is always through your channel's own webhook. (Anyone already using a pasted bot token is switched to "my own bot" automatically, so nothing changes for them.)

## 0.8.37

Fixed the map's left panel cutting off its lower tools on shorter windows: the top section (base map layers and island overlays) now scrolls on its own, so the Layers / GM spawn / Water / Fishing / Locations tabs below it are always reachable.
Added baked-in group transport so players don't have to paste anything: a build can carry the group's read-only bot token, channel id and webhook, and any of those a player leaves blank falls back to the baked value (a typed-in value still wins). The baked details stay out of the source repo and are never written into a profile, so rotating them in a new build just works.

## 0.8.36

Changed the impersonation check to use the in-game character name only (not the Steam platform name): in admin mode, a shared display name that doesn't match the known character for its SteamID is flagged red.
Added a First seen time to the Watch log next to Last seen, so a brand-new identity combo that just appeared stands out — the main signal when running PNUT, which has no player database to name-check against.

## 0.8.35

Added a Watch tab on the map that logs every unique SteamID / display name / Discord combo this client sees over location sharing (newest info kept, no location or per-sighting history). It flags combos that collide — one SteamID across several Discord accounts, one Discord account across several SteamIDs, or one name across several SteamIDs — as a multi-accounting or impersonation signal, and you can purge the log any time.
Added red highlighting of suspicious shared markers on the map: flagged combos show red, and in admin mode a shared display name that doesn't match the known character for its SteamID is flagged too (admin can reverse-look-up the real name from the player list). Toggle it on the Watch tab.
Changed shared positions to also carry the broadcaster's verified Discord name as meta, so impersonation checks have more to go on.

## 0.8.34

Added the SACC Discord sign-in app, so "Log in with Discord" in Settings → Location sharing now works: sign in with your own Discord account to share a verified identity.

## 0.8.33

Changed location sharing to prove who each marker is, and to split the Discord access into safer pieces. Sign in with your own Discord account (Settings → Location sharing → Log in with Discord) and your marker carries your verified Discord identity; SACC also detects your SteamID64 from the local Steam install and attaches it, so a shared position is tied to a real account instead of a typed-in name. The group no longer shares one all-powerful bot token: reading the channel uses a read-only bot (invited with View Channel + Read Message History only — it can't post, delete or manage anything), and posting your own position uses a post-only channel webhook (it can't read or manage anything). Neither credential can act as an owner, and if either leaks the worst case is reading locations you already share or spamming one channel. (Discord login activates once the app's sign-in id is configured in the build.)

## 0.8.32

Added location sharing (the PNUT "Update Tracker"): share your position with your group over a Discord channel and see each other on the map. One person makes a free Discord bot, invites it to a channel, and shares the bot token and channel id with the group; everyone pastes those into Settings → Location sharing, picks a display name, and turns on sharing. Broadcasting your own position is opt-in (off = watch only); friends show as green markers and drop off after a few minutes without an update. Nothing is hosted by us — the clients talk straight to Discord.

## 0.8.31

Changed player mode (PNUT) to also hide the map's Flags, Vehicles and player-tracking rows on the left panel, since those read live data from the game — so player mode now shows only the navigation tools.

## 0.8.30

Added a PNUT toggle up in the header (next to Dry run and On top) that switches into player mode live — hiding all the admin tools — and back, and remembers your choice.
Added resizable, collapsible side panels on the Map: drag the dividers either side of the map to resize the left and right panels, and use the ‹ / › buttons at the map edges to hide or show them.
Changed the Locations list to scroll sideways so all its columns are reachable in the narrow panel.

## 0.8.29

Changed Locations to live with the other map tools (alongside Layers, GM spawn and Fishing on the map's left panel) instead of the Tools menu, since saved locations are map data.
Added a player edition, PNUT-SACC (Personal Navigation & Update Tracker): launch SACC with the `--player` argument (or set the SACC_PLAYER environment variable) and it runs as a navigation-only app — map, minimap, fishing and saved locations — with every admin tool hidden, its own name and branding, and its own settings folder so it never touches an admin install. (First step toward the standalone player app; location sharing comes next.)

## 0.8.28

Changed the window to put the map front and centre: the tab strip now shows just the Map, and the other panels open from menus at the top right — Tools for Kits, Spawner, Missions, Locations and Macros, and View for Console, Log and Settings. Click the Map tab to come back. (First step of a map-centred redesign.)

## 0.8.27

Changed the View menu to sit at the top-right.

## 0.8.26

Changed the tab order so the map comes first: Map, Kits, Spawner, Missions, then the rest.
Changed Console, Log and Settings to open from a new View menu at the top instead of sitting in the tab strip, so the strip stays focused on the things you use most.
Changed your settings to survive an upgrade: if a new version can't read part of your saved profile, your preferences are kept instead of being reset to defaults (the old file is set aside, not lost).
Fixed the Fishing panel's double scrollbar — the species list is now the only thing that scrolls.

## 0.8.25

Added a Units setting: pick feet or metres for heights (the minimap's AGL and MSL) and metric or imperial for distances. Heights default to feet; distances default to metres and kilometres.

## 0.8.24

Added an altitude readout to the position minimap: each time your coordinates are copied it shows your height above sea level (MSL), and your height above the ground (AGL) when a terrain grid is loaded.
Added recommended baits to the Fishing map: each fish now lists the baits that catch it, best first, with the community-documented attraction percentage (the base game doesn't publish a bait-to-fish table, so these come from community documentation).

## 0.8.23

Fixed the Fishing map not showing where a saltwater fish lives: selecting one (tuna, dentex, orata, sardine) now tints the sea gold, the way selecting a freshwater fish outlines its rivers and lakes.

## 0.8.22

Added a Fishing map. On the Map tab's new Fishing panel, turn on "Show fishing map" and a time-of-day slider drives the whole island: drag it and the fish that are actually biting at that hour light up. Each of the 14 base-game species is listed with its water (sea or rivers and lakes), its size, and the hours it bites — all read from the game's own fishing data. Tick "Tint water" to shade the fresh water apart from the sea, and "Scatter fish" to sprinkle the biting species' icons over the water they live in. Click a lake, river or the sea to read off exactly what's biting there right now, or click a species to highlight its water. (Bait and the radioactive nuclear-plant water are coming in a later pass.)
Changed the hand water-editing tools to be dev-only (set the SACC_DEV environment variable): the water now ships finalized and read-only, and the Fishing map draws on it.

## 0.8.21

Changed the hand-editable Water layer to keep the sea from the game's own detection instead of an editable sea shape: the saltwater sea is drawn from the terrain (everything below sea level, the island and the Z archipelago) underneath your hand-drawn water, so the detected sea and your rivers and lakes read as one complete hydrology map. Edit your fresh water — rivers and lakes — and leave the sea to the detection.

## 0.8.20

Added undo and redo to water editing. Press Ctrl+Z to take back your last change — move, add or delete a vertex, move or delete a whole shape, draw a new one, or flip salt/fresh — and Ctrl+Y (or Ctrl+Shift+Z) to put it back. The Water tab also has Undo and Redo buttons.

## 0.8.19

Added a hand-editable Water layer. The Map tab now has a Water tab: turn on "Edit water by hand" and the water becomes shapes you can reshape yourself, the way you'd edit a shape on an online map — drag a vertex to move it, click the dot on an edge to add a vertex, right-click a vertex to delete it, or drag a whole shape to move it (Delete removes the selected shape).
Added "New area" and "New path" to trace your own lakes, seas and rivers: click the map to lay down points, then double-click or Enter to finish (Esc cancels, Backspace undoes a point).
Added a per-shape salt/fresh flag in the shape list, so you can mark which water is sea and which is lake or river.
Changed the Water layer to start from the whole island's water traced from the base-game map, and to draw that editable water instead of the older mined version. Your edits save to your own copy automatically; "Reset to traced" restores the original.

## 0.8.18

Changed rivers on the Water bodies layer to fill the valley they run through again: each river's water is traced out to its real banks — flooded from the terrain below the water line and bounded so it can't spill onto dry land — then smoothed, so a river widens through basins and river mouths and narrows in gorges instead of being a fixed-width ribbon.

## 0.8.17

Changed lakes on the Water bodies layer to stop at the real waterline — trimmed to where the ground actually sits below the water, so they no longer spill onto the banks — with the shoreline smoothed so the trim reads as a clean curve instead of a jagged edge. Lakes whose bed the game doesn't model keep their full smooth outline.

## 0.8.16

Fixed lakes on the Water bodies layer drawing with jagged, sawtooth edges; they're back to the smooth shoreline outlines traced from the game's water meshes.

## 0.8.14

Changed lakes and ponds on the Water bodies layer to follow their real shoreline, traced from the game's own water-surface meshes, instead of the rough four-corner box they were drawn as before — so a lake now hugs its banks and no longer spills a straight-edged slab across the surrounding land.

## 0.8.13

Changed rivers on the Water bodies layer to draw at their true in-game width: a fixed-width ribbon, taken straight from the game's own river mesh, laid along each river's course — so rivers read at a consistent, realistic size, join up with their tributaries, and no longer flood out across the valley or pinch to a thin line.

## 0.8.12

Fixed the kit list scrolling to a different spot whenever you edited a kit — the view now stays exactly where you're looking while kits re-sort and item counts update underneath.

## 0.8.8

Changed the kit folder collapse control to a themed chevron that fits the rest of the app.
Changed the Kits "Remove item" button to remove every selected item at once, not just one (Ctrl- or Shift-click to select several).

## 0.8.7

Added collapsing kit folders: click a folder's header in the kit list to fold its kits away, so a long list stays manageable; folders stay folded as you keep editing.
Fixed the kit list still nudging its scroll position when you edited a kit — the view now holds firm while kits re-sort underneath.

## 0.8.6

Added moving or copying items between kits by dragging: multi-select items (Ctrl- or Shift-click) and drag them onto another kit in the list — copied by default, or tick Move to take them out of the first kit, with a prompt to add all, skip duplicates, or just remove.
Added mouse-wheel scrolling of the kit list while you drag items over it, so you can reach kits that are off-screen.
Changed kit saving to "Save all kits" with autosave: kit edits save automatically 10 minutes after your last change (with a 60-second warning you can stop), on demand, and on exit — turn autosave off in the Kits tab.
Changed a kit's name and folder to save the moment you finish editing them.
Fixed the kit list jumping to the top when you edit a kit; the view now stays put while kits re-sort underneath.

## 0.8.5

Changed rivers on the Water bodies layer to fill the valley floor they actually run through — flooded from the terrain below each river's water line and kept to the channel — instead of a drawn band that could pinch thin or throw stray segments. Lakes and reservoirs fill from their own mined shape.

## 0.8.4

Changed rivers on the Water bodies layer to follow the land: each river is now filled out to its real banks, worked out from the valley the river carved into the terrain, so it widens through basins and river mouths and narrows in gorges instead of being a fixed-width line.

## 0.8.3

Changed rivers on the Water bodies layer to stay readable as ribbons when the whole map is in view, widening to their real size as you zoom in (they were showing as a thin centre line).
Fixed dragging items between kits: Ctrl- or Shift-clicking to multi-select no longer starts a drag by accident, and a crash when dragging while a cell was being edited is gone.

## 0.8.2

Changed the Water bodies layer so it matches the real map: the sea is now drawn from the terrain (everywhere below sea level), so it follows the true coastline and includes the southern Z islands, and the stray off-map patch in the north is gone. Rivers now show at their real width instead of a thin centre line.

## 0.8.1

Added moving items between kits by dragging: multi-select items in a kit's list (Ctrl- or Shift-click), drag them onto another kit in the left-hand list, and choose whether to add them all, skip ones that kit already has, or just remove them from the first kit.

## 0.8.0

Added a Water bodies map layer: the island's rivers, lakes and the ocean, drawn over the Map tab — rivers as blue lines, lakes in light blue, the sea in a deeper blue. Toggle it under Island overlays. It's mined straight from the base game, so it matches the real coastline and waterways; freshwater fish live in the rivers and lakes, saltwater fish in the sea.

## 0.7.7

Changed how the add-item box highlights a kit's existing items: instead of hiding everything that doesn't match what you type, every item stays on the list — the matching ones rise to the top and are tinted, so you can see at a glance whether an item is already in the kit.

## 0.7.6

Changed the "set a property" controls on the Vehicles tab: pick Health, Fuel or Battery from a list, then Set Full, Set Empty, or Set to Value with your own number — instead of typing the property name.
Added a "Destroy this vehicle?" prompt, with a "Don't show this again" option, when you set Health to 0 on the vehicle you're sitting in, since that destroys it.

## 0.7.5

Added a Vehicles tab to the Map's right bar, next to Players: the spawned vehicles as a list (name, ID, sector) that stays in step with the map — click a vehicle on the map to select it in the list, or a list row to highlight it on the map.
Added vehicle actions in that tab: Teleport to (moves you to the vehicle), Delete (destroys it, asking first), and a Set field for the vehicle you're currently sitting in (health, fuel, battery and the like).
Changed the Car ID filter: it moved from the Map's left Layers panel onto the Vehicles tab, and now narrows both the list and the map together.

## 0.7.4

Changed deleting locations: select several at once (Ctrl-click or Shift-click, or Delete key) and remove them in one step, and SACC now asks before any location is deleted.

Changed how kits save: edits are kept in memory and written only when you press Save, with a red "unsaved changes" marker, a Revert button, and a Save / Discard / Cancel prompt before you leave a kit with unsaved edits — switching kits, switching tabs, or closing — so a kit's work is hard to lose or overwrite by accident.

## 0.7.3

A big one: player management now lives on the map, base map layers stack with transparency, and the spawner knows far more about every item.

Fixed automatic position copying crouching your character instead of copying — it now holds Ctrl properly around the C press.

## 0.7.2

Removed the separate "Minimap map type" setting — the minimap now follows the main map's layer stack instead.

## 0.7.1

Changed the minimap to mirror the Map tab's base-layer stack: the same layers, transparency and order, temperature included.

## 0.7.0

Added stacked map base layers — turn Regular and Tactical on together, fade each with its own transparency, and reorder which sits on top.
Added Temperature as a map layer, so it stacks, fades and reorders with the rest instead of being a standalone toggle.

## 0.6.7

Changed the Kits add-item filter to stay put when you switch kits or add and remove items, so you can filter once and apply the same item to many loadouts.

## 0.4.42 – 0.6.6

The player list and item data got a big overhaul across these releases.

Added the player list to the Map tab's right bar — search, online/offline toggles, and the selected player highlights on the map.
Added a player details pop-out: double-click a list row or a map dot for every detail (Steam name, SteamID64, fame, account, gold, sector, location, last seen) and every action — go to, bring, locate, use as target, mark/move to dest, fame, money, mute, kick, ban, and per-player track show and export.
Added a Player database window with the full multi-column table (Refresh, Paste, Import SAH, Clear, online-only, search), its selection synced with the bar and the map.
Added item metadata to the spawner, kits and favorites — readable names and descriptions, weight, inventory grid size, rarity, trader buy and sell prices, fame to buy, and which DLC an item belongs to, keyed by spawn code.
Added a terrain-lift height offset to GM spawning, to raise spawns off the terrain grid's ground.
Changed the map's teleport target to the one selected player, so right-clicking a spot reads "Teleport &lt;name&gt; here" and moves that player.
Removed the separate Players tab; its list and actions moved onto the Map.

## 0.4.41

Added an automatic Ctrl+C timer so the position minimap refreshes where you are without you pressing it (only while SCUM is focused).

## 0.4.40

Added a map type for the minimap, independent of the Map tab (later folded into the shared layer stack in 0.7.x).

## 0.4.39

Changed the minimap so its map fills the window at any size and rotation.

## 0.4.38

Fixed map labels on the minimap so they stay upright when the minimap is rotated.

## 0.4.37

Added minimap rotation to your direction of travel, with a North arrow, and made the minimap mirror the main map's layers.

## 0.4.36

Added a position minimap overlay driven by SCUM's Ctrl+C coordinate copies, and themed the map's right-click menu.

## 0.4.35

Changed the Spawner categories: added Alcohol and Vehicle Parts and shrank the catch-all Other.

## 0.4.34

Fixed colour cans showing under Food, and themed checkbox text.

## 0.4.33

Added Favorites as its own Spawner category with a toggle button, and themed the pop-up windows.

## 0.4.32

Added click-to-select in the Spawner and a "To spawn" basket for queueing several items.

## 0.4.31

Added Spawner sub-tabs and category filters, and themed the buttons.

## 0.4.22 – 0.4.30

A run of theming and layout work: colour schemes applied across comboboxes, tabs, lists, scrollbars, tab backgrounds and inner content, a two-column Settings layout, and a general GUI best-practice pass.

Fixed colour schemes not applying, a Settings colour-scheme row overlap, and invisible header checkbox labels.

## 0.4.21

Added dark colour schemes and themed text fields.

## 0.4.20

Added colour schemes.

## 0.4.19

Added an optional DespawnLifetime on GM and catalog spawns, so spawned things can clean themselves up after a time.

## 0.4.18

Added a Temperature heatmap overlay on the map, estimated from terrain altitude.

## 0.4.17

Added mech patrol paths and location names to the map's island overlays.

## 0.4.16

Added a terrain height grid and island map overlays (threat zones, hunting areas), so GM spawns can land on real ground.

## 0.4.14

Added the Missions tab — a second map for planning multi-phase events with spawn pins, trigger and hold radii, reusable prefab scenes, a run sequencer and cleanup. SACC's code is now licensed under GPL-3.0.

## 0.4.13

Added player tracking: read `#ListPlayers` on a timer, record everyone's positions, draw their trajectories on the map, and export the tracks as CSV.

## 0.4.12

Added learned ground (SACC remembers measured ground heights to make later GM spawns land first try) and capture-your-location from SCUM's log.

## 0.4.10

Added filled containers to kits.

## 0.4.9

Added a Spawner container builder for `#SpawnInventoryFullOf` — pick a container and items and the game fills it to its limit.

## 0.4.8

Changed ground-finding so zombie groups and beepers climb to the ground like NPC squads do.

## 0.4.7

Fixed reading `#ListSpawnedVehicles` to match the exact layout the game prints.

## 0.4.6

Changed the GM height guess to be more accurate, widened the ground-climb range, and added a car-ID filter to the Vehicles layer.

## 0.4.5

Added ground-finding for GM NPC squads, so `#SpawnArmedNPC` lands on the surface instead of being refused.

## 0.4.4

Added the game's own item list (from `#ListItems`), a Vehicles map layer, real animal blueprint names, and capture-my-location.

## 0.4.3

Fixed the Players list to read the real `#ListPlayers` layout.

## 0.4.2

Added an All-layers checkbox and per-section checkboxes to the Map's layer panel.

## 0.4.1

Added paged `#ListFlags` reading and more GM height-source options.

## 0.4.0

Added the GM spawn panel and WhalleyBot export (copy spots and scripts in WhalleyBot's own formats).

## 0.3.3

Changed large spawns to split into lines of at most 10, and made magazines spawn full by default.

## 0.3.2

Added online-player and flag map layers, and player list filters.

## 0.3.1

Added sector and keypad grid overlays to the map.

## 0.3.0

Added the Map tab, with the SCUM island map and its points of interest from scum-map.com (shown with permission).

## 0.2.6

Added item icons, type-ahead item search, Fill-magazines, and creating kits from scratch.

## 0.2.3

Changed command sending to focus the game reliably and batch the chat input, and added a per-item StackCount.

## 0.2.0

Added named item kits (loadouts) and importing from SCUM Admin Helper.

## 0.1.0

First release. A desktop console for SCUM server admins: a searchable command catalog with a generated form, a live preview of the exact line, and a dry-run safety mode that types commands into the game's chat for you.
