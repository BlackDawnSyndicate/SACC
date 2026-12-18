using System.Text.Json.Serialization;
using Sacc.Core;
using Sacc.Core.Intel;

namespace Sacc.Core.Model;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum InputMode
{
    /// <summary>Put the line on the clipboard and press Ctrl+V in the chat box.</summary>
    Paste,
    /// <summary>Type the line character by character as Unicode key events.</summary>
    Type,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MinimapMode
{
    /// <summary>Show the minimap only when coordinates are copied (Ctrl+C in game), then fade it out.</summary>
    OnCopy,
    /// <summary>Keep the minimap on screen the whole time; the marker moves as new coordinates come in.</summary>
    Always,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum HeightUnit
{
    /// <summary>Feet (default): altitude readouts such as the minimap's AGL and MSL.</summary>
    Feet,
    /// <summary>Metres.</summary>
    Metres,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DistanceUnit
{
    /// <summary>Meters and kilometers (default).</summary>
    Metric,
    /// <summary>Feet and miles.</summary>
    Imperial,
}

public sealed class Settings
{
    public string ProcessName { get; set; } = "SCUM";
    public string ChatKey { get; set; } = "T";
    public InputMode InputMode { get; set; } = InputMode.Type;
    public int FocusDelayMs { get; set; } = 200;
    public int ChatOpenDelayMs { get; set; } = 150;
    public int BeforeEnterDelayMs { get; set; } = 80;
    public int AfterSendDelayMs { get; set; } = 300;
    /// <summary>SCUM keeps chat open after Enter; SACC then opens it once per batch and presses Escape at the end.</summary>
    public bool ChatStaysOpenAfterSend { get; set; } = true;
    public int CloseDelayMs { get; set; } = 150;
    public int ClipboardCaptureTimeoutMs { get; set; } = 2500;
    public bool RestoreClipboard { get; set; } = true;
    public bool ReturnFocusToSacc { get; set; }
    /// <summary>Seconds between #ListPlayers reads while player tracking is on.</summary>
    public int TrackIntervalSeconds { get; set; } = 60;
    /// <summary>Seconds between #ListPlayers reads while a mission phase has spawns waiting on player positions.</summary>
    public int MissionPollSeconds { get; set; } = 15;
    /// <summary>Your own character (Settings → your SteamID64) doesn't set off or hold mission spawns.</summary>
    public bool MissionIgnoreMe { get; set; } = true;
    public bool DryRun { get; set; } = false;
    public bool ConfirmDangerous { get; set; } = true;
    /// <summary>Kits tab: save all kits automatically 10 minutes after the last change (with a 60-second warning).</summary>
    public bool KitAutosave { get; set; } = true;
    /// <summary>Set by "Don't show this again" on the Vehicles tab's "destroy this vehicle?" (Health → 0) prompt.</summary>
    public bool SuppressDestroyVehiclePrompt { get; set; }
    public bool AlwaysOnTop { get; set; }
    /// <summary>Command-palette (Ctrl+K) recent picks, newest first; kind-prefixed ids (nav:/cmd:/loc:).</summary>
    public List<string> PaletteRecents { get; set; } = new();
    /// <summary>Your own SteamID64, used as the default target for self-commands.</summary>
    public string MySteamId { get; set; } = "";
    public int HistoryLimit { get; set; } = 500;
    /// <summary>Largest amount put in one #SpawnItem line; bigger kit counts are split.</summary>
    public int MaxSpawnPerCommand { get; set; } = 10;
    /// <summary>StackCount sent for "Full". No magazine holds more than 100, and the game caps overflow.</summary>
    public int FullStackCount { get; set; } = 200;
    /// <summary>Spawner: send the Full StackCount for magazines when no StackCount is entered.</summary>
    public bool SpawnerFillMagazines { get; set; } = true;
    /// <summary>Regex identifying magazine codes, for the "Fill magazines" options.</summary>
    public string MagazinePattern { get; set; } = "^(Magazine_.*|M1_Clip)$";
    /// <summary>scum-map.com marker categories shown on the Map tab.</summary>
    public List<int> MapVisibleCategories { get; set; } = new();
    public string MapType { get; set; } = "Regular";
    /// <summary>The Map tab's GM spawn choices, by action key (animals, npcs, zombies, …).</summary>
    public Dictionary<string, GmChoice> Gm { get; set; } = new();
    /// <summary>GM spawn height sources; the closest enabled one within 300 m wins.</summary>
    public bool GmHeightFromMarkers { get; set; } = true;
    public bool GmHeightFromMe { get; set; } = true;
    public bool GmHeightFromPlayers { get; set; } = true;
    public bool GmHeightFromVehicles { get; set; } = true;
    /// <summary>Ground measured by earlier climbs (ground.json); within 30 m it beats every other source.</summary>
    public bool GmHeightFromLearned { get; set; } = true;
    /// <summary>The landscape height grid (terrain.scgh), the game's own ground; when loaded it is the top source, under a set height.</summary>
    public bool GmHeightFromTerrain { get; set; } = true;
    /// <summary>
    /// Centimetres added to a terrain-grid height only. The landscape heightfield sits below the walkable surface
    /// entities rest on (calibrated against 115 measured spawn climbs: the grid read ~1.5 m low, never high, so
    /// un-climbed spawns like items sank). +150 ≈ centres that bias on the real surface. Terrain source only, so
    /// learned/marker heights are untouched; this is on top of <see cref="GmHeightOffset"/>.
    /// </summary>
    public double GmTerrainLiftCm { get; set; } = 150;
    /// <summary>
    /// Ground-checked GM spawns (NPC squads, zombies) climb to the surface: from the height guess minus
    /// <see cref="GmClimbRange"/> up to plus it, in <see cref="GmClimbStep"/> steps, stopping at the first
    /// step the game doesn't refuse. Each step waits up to <see cref="GmClimbWaitMs"/> for a refusal in SCUM's log.
    /// </summary>
    public bool GmFindGround { get; set; } = true;
    public double GmClimbRange { get; set; } = 3000;
    public double GmClimbStep { get; set; } = 300;
    public int GmClimbWaitMs { get; set; } = 2000;
    /// <summary>
    /// Kits and mission items climb a spotter first: <see cref="GmSpotterItem"/> is sent from below the height
    /// guess upwards, the same way as an NPC climb, and the rest of the gear goes where the game first answers
    /// "Spawned". Needs SCUM's log; off, or without the log, the gear goes at the height guess.
    /// </summary>
    public bool GmSpotItems { get; set; } = true;
    public string GmSpotterItem { get; set; } = "Stone_Small";
    /// <summary>DespawnLifetime (seconds) appended to GM NPC/zombie/animal/razor spawns; empty = omit it. You set it manually.</summary>
    public string GmDespawnLifetime { get; set; } = "";
    public bool GmHeightFromLocations { get; set; } = true;
    /// <summary>When on, GM spawns use <see cref="GmSetHeight"/> and ignore every other source.</summary>
    public bool GmUseSetHeight { get; set; }
    public double GmSetHeight { get; set; }
    /// <summary>Added to whichever height is chosen (world units, cm), e.g. to drop things from above the ground.</summary>
    public double GmHeightOffset { get; set; }    /// <summary>Z used when teleporting to a clicked map spot that has no known height (scum-map.com uses 0).</summary>
    public double MapTeleportZ { get; set; }
    public GridStyle MapGrid { get; set; } = GridStyle.Sectors;
    /// <summary>Map tab: draw the island's threat zones (from the bundled map-features), off by default.</summary>
    public bool MapShowThreatZones { get; set; }
    /// <summary>Map tab: draw the island's hunting areas (from the bundled map-features), off by default.</summary>
    public bool MapShowHuntingAreas { get; set; }
    /// <summary>Map tab: draw the mech/sentry patrol paths (from the bundled map-features), off by default.</summary>
    public bool MapShowPatrolPaths { get; set; }
    /// <summary>Map tab: draw the island's location names (from the bundled map-features), off by default.</summary>
    public bool MapShowLocations { get; set; }
    /// <summary>Map tab: draw the island's water bodies — rivers, lakes, the ocean (from the bundled map-features), off by default.</summary>
    public bool MapShowWater { get; set; }
    /// <summary>Map tab: draw the saltwater sea (from the terrain grid) as its own overlay, separate from freshwater
    /// (<see cref="MapShowWater"/>), off by default. Additive — never renames an existing setting (S-018).</summary>
    public bool MapShowSea { get; set; }
    /// <summary>Map tab: draw your own hand-drawn annotations (areas and paths); on by default so a shape you draw shows
    /// at once. Additive — never renames an existing setting (S-018).</summary>
    public bool MapShowAnnotations { get; set; } = true;
    /// <summary>Map tab: dim player and friend markers by how long ago they were last seen (the temporal model's
    /// fresh-vs-historic cue), on by default. Recent reads stay bright; stale positions fade toward a floor.
    /// Additive — never renames an existing setting (S-018).</summary>
    public bool MapFadeByAge { get; set; } = true;
    /// <summary>Map tab: draw a player presence heatmap over the observation log — where the selected player (or
    /// everyone, if none is selected) has been seen, binned by density. Off by default. Additive (S-018).</summary>
    public bool MapShowHeatmap { get; set; }
    /// <summary>Heatmap time window in hours; 0 = all recorded history. Additive (S-018).</summary>
    public int MapHeatmapWindowHours { get; set; }
    /// <summary>Intel tab: run co-location / link analysis over the observation log — which players are most
    /// often seen near each other. Off by default (it scans history on each read). Additive (S-018).</summary>
    public bool ShowAssociations { get; set; }
    /// <summary>Watchbox tab: flag pattern-of-life breaks — a player seen at an unusual hour or far from their
    /// usual area, judged against their recorded history. Surfaced through the watchbox alert surface (on-map
    /// notice + optional chime). Off by default (it scans history on each read). Additive (S-018).</summary>
    public bool FlagPatternBreaks { get; set; }
    /// <summary>Line-of-sight tool: the observer's eye height above the ground, in cm (default ~1.8 m).
    /// Additive — the initializer keeps old profiles (which lack the key) at a sensible height, not 0 (S-018).</summary>
    public double LosObserverHeightCm { get; set; } = 180;
    /// <summary>Line-of-sight tool: the target's height above the ground, in cm (default ~1.8 m). Additive (S-018).</summary>
    public double LosTargetHeightCm { get; set; } = 180;
    /// <summary>Line-of-sight tool: account for Earth's curvature along the sight line. Off by default (negligible
    /// over a SCUM-sized map, but available for long shots). Additive (S-018).</summary>
    public bool LosUseCurvature { get; set; }
    /// <summary>Viewshed tool: how far the sweep looks, in cm (default 500 m). Reuses the LOS eye/target heights and
    /// curvature. Additive — the initializer keeps old profiles off 0 so the tool has a sensible radius (S-018).</summary>
    public double ViewshedRadiusCm { get; set; } = 50_000;
    /// <summary>Map tab: draw the altitude-based average-temperature heatmap (needs the terrain grid), off by default.</summary>
    public bool MapShowTemperature { get; set; }
    /// <summary>Map tab: the base-map layer stack (tile types + temperature), top-to-bottom, with per-layer
    /// visibility and opacity. Reconciled with the map's offered types on load; empty until first used.</summary>
    public List<MapLayerState> MapLayers { get; set; } = new();
    /// <summary>Map tab: per-overlay opacity (0.05–1), keyed by overlay id (e.g. "threat", "water", "tracks"), for
    /// the area overlays shown in the unified Overlays list. Visibility stays on the individual MapShow* flags;
    /// this only adds the fade. Absent key = fully opaque. Additive — never renames an existing setting (S-018).</summary>
    public Dictionary<string, double> MapOverlayOpacity { get; set; } = new();
    /// <summary>Map tab: the draw order of the area overlays (place names, patrol, hunting, threat, water) in the
    /// unified Overlays list, top-to-bottom (index 0 draws on top). Reconciled against the known overlays on load,
    /// so a stale or partial save still yields all five. Empty = the default order. Additive (S-018).</summary>
    public List<string> MapOverlayOrder { get; set; } = new();
    /// <summary>Map tab: your watchboxes — if-then rules that alert when a player enters/leaves one of your drawn
    /// areas (Phase D). Each references an annotation area by id. Additive (S-018).</summary>
    public List<Watchbox> Watchboxes { get; set; } = new();
    /// <summary>Map tab: play a chime when a watchbox fires (in addition to the on-map notice), on by default. Additive (S-018).</summary>
    public bool WatchboxChime { get; set; } = true;
    /// <summary>The app's color scheme (see ThemeManager): changes the header and accent colors. "Default" keeps the original look.</summary>
    public string Theme { get; set; } = "Default";
    /// <summary>Player edition (PNUT-SACC): hide every admin tool and run as a navigation-only app. Toggled from the header.
    /// On by default, so a new install starts on PNUT only; the first-time setup asks whether you are a server admin.</summary>
    public bool PlayerMode { get; set; } = true;
    /// <summary>Developer settings, switched on from the header's Settings menu. Shows the Developer Options button; off hides it.</summary>
    public bool ShowDeveloperOptions { get; set; } = false;
    /// <summary>Ask GitHub for a newer SACC release each time SACC starts, and offer to download it. On by default; the
    /// Help menu's Check for updates works either way. Additive — never renames an existing setting (S-018).</summary>
    public bool CheckForUpdates { get; set; } = true;

    // PNUT location sharing (over a group's Discord channel).
    /// <summary>Master switch for location sharing (read others and, if broadcasting, post your own).</summary>
    public bool ShareEnabled { get; set; } = true;
    /// <summary>Set once the first-time sharing question has been answered. Until then nothing is broadcast, whatever
    /// <see cref="ShareBroadcast"/> says. Additive — never renames an existing setting (S-018).</summary>
    public bool ShareSetupDone { get; set; }
    /// <summary>Opt-in: post your own position to the channel. Off = you only watch others.</summary>
    public bool ShareBroadcast { get; set; } = true;
    /// <summary>Use your own read bot token (<see cref="ShareBotToken"/>) instead of the build's baked generic SACC bot. Default false = built-in bot. Recommended on for PvP or shared servers.</summary>
    public bool ShareUseOwnBot { get; set; }
    /// <summary>Your own read-only Discord bot token (View Channel + Read Message History only), used only when <see cref="ShareUseOwnBot"/> is on.</summary>
    public string ShareBotToken { get; set; } = "";
    /// <summary>The Discord channel id locations live in (read by the bot).</summary>
    public string ShareChannelId { get; set; } = "";
    /// <summary>The post-only channel webhook URL your own position is posted through.</summary>
    public string ShareWebhookUrl { get; set; } = "";
    /// <summary>Your saved PNUT servers (named channel, webhook and optional token). Additive — never renames an existing setting (S-018).</summary>
    public List<PnutServer> PnutServers { get; set; } = new();
    /// <summary>The nickname of the selected saved server, or blank for the built-in server. Additive — never renames an existing setting (S-018).</summary>
    public string PnutActiveServer { get; set; } = "";
    /// <summary>Your display name on the shared map (defaults to your verified Discord name).</summary>
    public string ShareName { get; set; } = "";
    /// <summary>A short free-text status you broadcast with your position (≤144 bytes); friends see it on click or as a flag.</summary>
    public string ShareStatusMessage { get; set; } = "Roaming";
    /// <summary>A preset status tag (Mayday / Need a Ride / none) broadcast with your position; it changes your marker's icon on friends' maps.</summary>
    public ShareStatusTag ShareStatusTag { get; set; } = ShareStatusTag.None;
    /// <summary>Show every friend's status as a flag on the map (a 12-char preview), not only when you click them.</summary>
    public bool ShareShowMessageFlags { get; set; }
    /// <summary>Show sharers whose broadcast has no valid version and build hash. Off by default: such a sharer is hidden
    /// from the map and the sightings ledger, and the status line says how many were hidden. Additive — never renames
    /// an existing setting (S-018).</summary>
    public bool ShareAcceptUnverified { get; set; }
    /// <summary>Seconds between location-sharing updates (broadcast + poll). Clamped to a safe range for the webhook in use (see <see cref="ShareRate"/>). Default 20.</summary>
    public int ShareIntervalSeconds { get; set; } = ShareRate.DefaultSeconds;

    // Gentle alert chimes for shared-locations events. Master switch plus one per category; players can mute any of
    // them, or drop their own WAVs into %LocalAppData%\SACC\events\ to change the sounds (AppPaths.EventClip).
    /// <summary>Master switch for the shared-locations alert chimes (the four below).</summary>
    public bool ShareSoundsEnabled { get; set; } = true;
    /// <summary>Chime when a friend's tracking pin comes online.</summary>
    public bool ShareSoundOnline { get; set; } = true;
    /// <summary>Chime when a friend's tracking pin goes offline.</summary>
    public bool ShareSoundOffline { get; set; } = true;
    /// <summary>Chime when a friend's marker is flagged as a suspected imposter.</summary>
    public bool ShareSoundImposter { get; set; } = true;
    /// <summary>Chime when a friend raises a distress status (Mayday / Need a Ride).</summary>
    public bool ShareSoundDistress { get; set; } = true;
    /// <summary>A stable id generated once, used only as a last-resort identity when you haven't signed in and no SteamID64 was found.</summary>
    public string ShareId { get; set; } = "";
    /// <summary>Your verified Discord user id, from signing in; empty until you do. The primary shared identity.</summary>
    public string ShareDiscordId { get; set; } = "";
    /// <summary>Your verified Discord display name, captured at sign-in.</summary>
    public string ShareDiscordName { get; set; } = "";
    /// <summary>Highlight shared markers in red when their identity looks suspicious (conflicting combos, or an admin name-vs-roster mismatch).</summary>
    public bool ShareHighlightSuspicious { get; set; } = true;
    /// <summary>How long a friend's last ping stays on your map, in seconds. 0 = keep it until a newer ping replaces it (never expire). Default 300 (5 min).</summary>
    public int ShareStaleSeconds { get; set; } = 300;

    /// <summary>Units for height readouts (the minimap's AGL and MSL). Default Feet.</summary>
    public HeightUnit HeightUnit { get; set; } = HeightUnit.Feet;
    /// <summary>Units for distance readouts. Default Metric (meters / kilometers).</summary>
    public DistanceUnit DistanceUnit { get; set; } = DistanceUnit.Metric;

    /// <summary>Show a position minimap overlay driven by the coordinates SCUM copies to the clipboard on Ctrl+C.</summary>
    public bool MinimapEnabled { get; set; }
    public MinimapMode MinimapMode { get; set; } = MinimapMode.OnCopy;
    /// <summary>Minimap zoom (scum-map native zoom level); higher is closer in.</summary>
    public double MinimapZoom { get; set; } = 5;
    /// <summary>OnCopy mode: seconds the minimap stays before fading out; each new Ctrl+C resets the timer.</summary>
    public double MinimapFadeSeconds { get; set; } = 6;
    /// <summary>Rotate the minimap so the player's direction of travel points up (a North arrow shows where north is). Off = north up.</summary>
    public bool MinimapRotate { get; set; } = true;
    /// <summary>Automatically press Ctrl+C in the game on a timer so the minimap refreshes your position without you pressing it (only while the game is focused).</summary>
    public bool MinimapAutoCopy { get; set; }
    /// <summary>Seconds between automatic Ctrl+C presses when MinimapAutoCopy is on.</summary>
    public double MinimapAutoCopySeconds { get; set; } = 3;
    /// <summary>Minimap overlay window position and size (screen pixels); left/top of -1 means the default top-right corner.</summary>
    public double MinimapLeft { get; set; } = -1;
    public double MinimapTop { get; set; } = -1;
    public double MinimapSize { get; set; } = 280;
    /// <summary>Draw concentric range rings centered on your position on the minimap.</summary>
    public bool MinimapRangeRings { get; set; }
    /// <summary>Distance between range rings, in meters.</summary>
    public double MinimapRangeStepM { get; set; } = 100;
    /// <summary>How the outer extent is set: false = by outer range (<see cref="MinimapRangeOuterM"/>), true = by a fixed ring count (<see cref="MinimapRangeCount"/>).</summary>
    public bool MinimapRangeByCount { get; set; }
    /// <summary>Outer range the rings reach, in meters (used when <see cref="MinimapRangeByCount"/> is false).</summary>
    public double MinimapRangeOuterM { get; set; } = 500;
    /// <summary>Number of rings (used when <see cref="MinimapRangeByCount"/> is true).</summary>
    public int MinimapRangeCount { get; set; } = 5;

    /// <summary>Turn the minimap into a flight HUD: altitude dials, airspeed/ground speed (km/h), a flight-path
    /// attitude indicator, and GPWS/stall audio warnings. Works best with Auto Ctrl+C on (needs regular fixes).</summary>
    public bool FlightMode { get; set; }
    /// <summary>Terrain warning height (AGL, meters): "woop woop / terrain / pull up" sounds below this while airborne.
    /// Stored in metres (the profile key never changes units); the UI shows and accepts it in feet. Default 200 ft.</summary>
    public double FlightTerrainWarnAglM { get; set; } = 60.96;   // 200 ft
    /// <summary>Predictive terrain warning: how many seconds ahead the flight path is checked. Default 10 s.</summary>
    public double FlightLookaheadS { get; set; } = 10;
    /// <summary>Predictive terrain warning: the clearance (metres) the flight path must keep above the ground. Default 30 m (about 100 ft).</summary>
    public double FlightClearanceM { get; set; } = 30;
    /// <summary>Stall warning speed (km/h): the stall callout sounds below this airspeed while airborne.</summary>
    public double FlightStallSpeedKmh { get; set; } = 90;
    /// <summary>Sink-rate warning (feet/minute): a "sink rate / pull up" callout sounds when descending faster than this
    /// while airborne. 0 disables it.</summary>
    public double FlightSinkRateWarnFpm { get; set; } = 1000;
    /// <summary>Landing inhibit height (AGL, meters): at or below this, warnings go silent (you're probably landing).
    /// Stored in metres (the profile key never changes units); the UI shows and accepts it in feet. Default 50 ft.</summary>
    public double FlightLandingInhibitAglM { get; set; } = 15.24;   // 50 ft
    /// <summary>Play the flight warning sounds. Off = instruments only, no audio (master switch over the three below).</summary>
    public bool FlightAudioEnabled { get; set; } = true;
    /// <summary>Play the predictive "woop woop / terrain / pull up" callout (the flight path meets the ground soon).</summary>
    public bool FlightTerrainAudio { get; set; } = true;
    /// <summary>Play the "altitude" callout (low height above ground, not climbing).</summary>
    public bool FlightAltitudeAudio { get; set; } = true;
    /// <summary>Play the "sink rate / pull up" callout.</summary>
    public bool FlightSinkRateAudio { get; set; } = true;
    /// <summary>Play the "stall" callout.</summary>
    public bool FlightStallAudio { get; set; } = true;
    /// <summary>Attitude-indicator source. False (default) = Camera: real pitch/bank/heading from the view rotator in
    /// SCUM's copy — exact in first-person, but level/flat in a third-person free-look. True = estimate from motion:
    /// flight-path pitch, bank inferred from turn rate (coordinated turn), heading from course over ground — works in
    /// any camera but is an approximation.</summary>
    public bool FlightAttitudeFromMotion { get; set; }

    /// <summary>Global hotkey that toggles flight mode (piloting) on/off, even while SCUM has focus. Stored as a
    /// <see cref="Sacc.Core.Hotkey"/> string; empty = unbound. Pick a combo the game doesn't use — a bound hotkey is
    /// captured system-wide, so the game won't see it. Default Alt+P.</summary>
    public string HotkeyFlightMode { get; set; } = "Alt+P";
    /// <summary>Global hotkey that toggles auto Ctrl+C position updating on/off, even while SCUM has focus. Stored
    /// as a <see cref="Sacc.Core.Hotkey"/> string; empty = unbound. Default Alt+O.</summary>
    public string HotkeyAutoCopy { get; set; } = "Alt+O";
    /// <summary>Global hotkey that zooms the minimap in one level. Stored as a <see cref="Sacc.Core.Hotkey"/> string;
    /// empty = unbound. Default the "+" key.</summary>
    public string HotkeyZoomIn { get; set; } = "Plus";
    /// <summary>Global hotkey that zooms the minimap out one level. Stored as a <see cref="Sacc.Core.Hotkey"/> string;
    /// empty = unbound. Default the "-" key.</summary>
    public string HotkeyZoomOut { get; set; } = "Minus";

    /// <summary>Global hotkey that toggles the admin God-mode cheat (#SetGodMode true/false). Stored as a
    /// <see cref="Sacc.Core.Hotkey"/> string; empty = unbound. No default — these cheat keys are opt-in so they don't
    /// capture a game key unasked.</summary>
    public string HotkeyGodMode { get; set; } = "";
    /// <summary>Global hotkey that toggles the admin Invincible/immortality cheat (#SetImmortality true/false). Stored
    /// as a <see cref="Sacc.Core.Hotkey"/> string; empty = unbound (no default).</summary>
    public string HotkeyImmortality { get; set; } = "";
    /// <summary>Global hotkey that toggles the admin Infinite-ammo cheat (#SetInfiniteAmmo true/false). Stored as a
    /// <see cref="Sacc.Core.Hotkey"/> string; empty = unbound (no default).</summary>
    public string HotkeyInfiniteAmmo { get; set; } = "";
}

public sealed class PlayerRecord
{
    public string SteamId { get; set; } = "";
    /// <summary>The in-game character name.</summary>
    public string Nickname { get; set; } = "";
    /// <summary>The Steam name ("Platform Name" in #ListPlayers).</summary>
    public string PlatformName { get; set; } = "";
    public long? Fame { get; set; }
    public double? Account { get; set; }
    public long? Gold { get; set; }
    public Vec3? Location { get; set; }
    public DateTime LastSeen { get; set; }

    [JsonIgnore]
    public string Display => string.IsNullOrWhiteSpace(Nickname) ? SteamId : $"{Nickname}  ({SteamId})";
}

public sealed class GmChoice
{
    public string Type { get; set; } = "";
    public int Count { get; set; } = 1;
}

/// <summary>A vehicle from #ListSpawnedVehicles.</summary>
public sealed class VehicleRecord
{
    public string Id { get; set; } = "";
    public string Code { get; set; } = "";
    public Vec3 Location { get; set; }
    /// <summary>The owner's SteamID64 ("STEAMID:…" in #ListSpawnedVehicles); empty for unowned vehicles.</summary>
    public string OwnerSteamId { get; set; } = "";

    /// <summary>The blueprint code without its "BPC_"/"BP_" prefix, for display (e.g. "Kinglet_Duster").</summary>
    [JsonIgnore]
    public string Name
    {
        get
        {
            var c = Code;
            if (c.StartsWith("BPC_", StringComparison.OrdinalIgnoreCase)) c = c[4..];
            else if (c.StartsWith("BP_", StringComparison.OrdinalIgnoreCase)) c = c[3..];
            return c.Length == 0 ? "Vehicle" : c;
        }
    }

    /// <summary>Name plus the in-game ID when there is one, e.g. "Kinglet_Duster #36045890".</summary>
    [JsonIgnore]
    public string Display => Id.Length > 0 ? $"{Name} #{Id}" : Name;
}

/// <summary>A base flag from #ListFlags.</summary>
public sealed class FlagRecord
{
    public string Id { get; set; } = "";
    public string OwnerSteamId { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public Vec3 Location { get; set; }

    [JsonIgnore]
    public string Label
    {
        get
        {
            var owner = !string.IsNullOrWhiteSpace(OwnerName) ? OwnerName : OwnerSteamId;
            var id = Id.Length > 0 ? $"Flag {Id}" : "Flag";
            return owner.Length > 0 ? $"{id} · {owner}" : id;
        }
    }
}

public readonly record struct Vec3(double X, double Y, double Z)
{
    public override string ToString() =>
        FormattableString.Invariant($"{X:0.###} {Y:0.###} {Z:0.###}");
}

public sealed class Bookmark
{
    public string Name { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
    public string Notes { get; set; } = "";
    /// <summary>Pin colour for the map, as a hex (#RRGGBB) or a named colour. Empty keeps the default orange pin.
    /// Lets a saved location double as a coloured annotation marker. Additive — never renames a key (S-018).</summary>
    public string Color { get; set; } = "";
}

public sealed class Macro
{
    public string Name { get; set; } = "New macro";
    public string Script { get; set; } = "";
}

public sealed class KitItem
{
    /// <summary>Game spawn code; null while an imported SAH id is still unresolved.</summary>
    public string? Code { get; set; }
    public int Amount { get; set; } = 1;
    /// <summary>Optional StackCount (rounds in a mag, units in a stack). Ignored when <see cref="StackFull"/> is set.</summary>
    public int? StackCount { get; set; }
    /// <summary>Spawn with Settings.FullStackCount; the game caps it at the item's real maximum.</summary>
    public bool StackFull { get; set; }
    /// <summary>The item's numeric id in an imported SCUM Admin Helper pack, kept so it can be re-resolved.</summary>
    public int? SahId { get; set; }

    [JsonIgnore]
    public string Display => Code ?? $"(unresolved SAH id {SahId})";
}

public sealed class Kit
{
    public string Name { get; set; } = "New kit";
    /// <summary>Folder-style grouping, e.g. "Event_Loadouts/Nest/Arctic".</summary>
    public string Group { get; set; } = "";
    public string Description { get; set; } = "";
    public List<KitItem> Items { get; set; } = new();
    /// <summary>Non-spawn admin commands run after the items (from text loadouts).</summary>
    public List<string> ExtraCommands { get; set; } = new();
    /// <summary>Spawn every magazine in the kit with the Full StackCount, whatever its own row says.</summary>
    public bool FillMagazines { get; set; } = true;
    /// <summary>Where the kit was imported from (file name, or zip!entry); empty for kits made in SACC.</summary>
    public string Source { get; set; } = "";
    public DateTime? SourceDate { get; set; }

    [JsonIgnore]
    public int UnresolvedCount => Items.Count(i => i.Code == null);

    [JsonIgnore]
    public string Label => SourceDate is { } d ? $"{Name}  ({d:yyyy-MM-dd})" : Name;

    /// <summary>
    /// Deep copy for editing. The clone has no Source, so re-importing the
    /// original file never replaces or duplicates it.
    /// </summary>
    /// <summary>"New kit", or "New kit 2", "New kit 3"… if taken.</summary>
    public static string UniqueName(string baseName, IEnumerable<string> takenNames)
    {
        var taken = new HashSet<string>(takenNames, StringComparer.OrdinalIgnoreCase);
        var name = baseName;
        for (int n = 2; taken.Contains(name); n++) name = $"{baseName} {n}";
        return name;
    }

    /// <summary>
    /// Add an item, or bump the amount of an existing row with the same code and stack
    /// settings (a different StackCount is a different row). Returns the row that holds it.
    /// </summary>
    public KitItem AddItem(string code, int amount, int? stackCount, bool stackFull)
    {
        var stack = stackFull ? null : stackCount is > 0 ? stackCount : null;
        var existing = Items.FirstOrDefault(i =>
            string.Equals(i.Code, code, StringComparison.OrdinalIgnoreCase) && i.StackFull == stackFull && i.StackCount == stack);
        if (existing != null)
        {
            existing.Amount += Math.Max(1, amount);
            return existing;
        }
        var item = new KitItem { Code = code, Amount = Math.Max(1, amount), StackCount = stack, StackFull = stackFull };
        Items.Add(item);
        return item;
    }

    public Kit Clone(IEnumerable<string> takenNames)
    {
        var taken = new HashSet<string>(takenNames, StringComparer.OrdinalIgnoreCase);
        var name = $"{Name} (copy)";
        for (int n = 2; taken.Contains(name); n++) name = $"{Name} (copy {n})";
        return new Kit
        {
            Name = name,
            Group = Group,
            Description = Description,
            Items = Items.Select(i => new KitItem
            {
                Code = i.Code, Amount = i.Amount, SahId = i.SahId, StackCount = i.StackCount, StackFull = i.StackFull,
            }).ToList(),
            ExtraCommands = ExtraCommands.ToList(),
            FillMagazines = FillMagazines,
        };
    }

    /// <summary>
    /// A faithful deep copy (same name, folder and source), for snapshotting a kit's last-saved
    /// state so in-progress edits can be saved deliberately or discarded. Unlike <see cref="Clone"/>,
    /// nothing is renamed and the Source is kept.
    /// </summary>
    public Kit Snapshot() => new()
    {
        Name = Name,
        Group = Group,
        Description = Description,
        Items = Items.Select(i => new KitItem
        {
            Code = i.Code, Amount = i.Amount, StackCount = i.StackCount, StackFull = i.StackFull, SahId = i.SahId,
        }).ToList(),
        ExtraCommands = ExtraCommands.ToList(),
        FillMagazines = FillMagazines,
        Source = Source,
        SourceDate = SourceDate,
    };

    /// <summary>
    /// Restore this kit's editable state from a <see cref="Snapshot"/>, keeping this instance's
    /// identity so anything bound to it updates in place.
    /// </summary>
    public void RestoreFrom(Kit snapshot)
    {
        Name = snapshot.Name;
        Group = snapshot.Group;
        Description = snapshot.Description;
        Items = snapshot.Items.Select(i => new KitItem
        {
            Code = i.Code, Amount = i.Amount, StackCount = i.StackCount, StackFull = i.StackFull, SahId = i.SahId,
        }).ToList();
        ExtraCommands = snapshot.ExtraCommands.ToList();
        FillMagazines = snapshot.FillMagazines;
        Source = snapshot.Source;
        SourceDate = snapshot.SourceDate;
    }
}

public sealed class HistoryEntry
{
    public DateTime Time { get; set; }
    public string Text { get; set; } = "";
    public string Status { get; set; } = "";
}

public sealed class Profile
{
    public const int CurrentVersion = 2;
    /// <summary>0 = saved before SACC 0.3.3, which added versioning; <see cref="Migrate"/> brings it up to date.</summary>
    public int Version { get; set; }
    public Settings Settings { get; set; } = new();

    public void Migrate()
    {
        // 1: magazines spawn full by default. Older profiles saved every kit with Fill magazines off.
        if (Version < 1) foreach (var k in Kits) k.FillMagazines = true;
        // 2: animal blueprints renamed to what the game accepts (BP_Wolf3 → BP_Wolf, …).
        if (Version < 2)
        {
            if (Settings.Gm.TryGetValue("animals", out var a)) a.Type = GmSpawn.CurrentAnimal(a.Type);
            foreach (var k in Kits)
            {
                foreach (var i in k.Items) if (i.Code != null) i.Code = GmSpawn.FixAnimalCommand(i.Code);
                k.ExtraCommands = k.ExtraCommands.Select(GmSpawn.FixAnimalCommand).ToList();
            }
            foreach (var m in Macros) m.Script = string.Join("\n", m.Script.Split('\n').Select(GmSpawn.FixAnimalCommand));
        }
        Version = CurrentVersion;
    }

    public List<PlayerRecord> Players { get; set; } = new();
    /// <summary>When the last #ListPlayers output was read; players seen then were online.</summary>
    public DateTime? PlayersListedAt { get; set; }
    /// <summary>The last #ListFlags result; each read replaces the whole list.</summary>
    public List<FlagRecord> Flags { get; set; } = new();
    public System.Collections.ObjectModel.ObservableCollection<Mission> Missions { get; set; } = new();
    public System.Collections.ObjectModel.ObservableCollection<MissionPrefab> Prefabs { get; set; } = new();
    public DateTime? FlagsListedAt { get; set; }
    /// <summary>The last #ListSpawnedVehicles result; used for GM spawn heights.</summary>
    public List<VehicleRecord> Vehicles { get; set; } = new();
    public DateTime? VehiclesListedAt { get; set; }
    public List<Bookmark> Bookmarks { get; set; } = new();
    /// <summary>Client-local ledger of unique (SteamID, display name, Discord id) combos seen over location sharing. Purgeable.</summary>
    public List<IdentitySighting> IdentitySightings { get; set; } = new();
    public List<Macro> Macros { get; set; } = new();
    public List<Kit> Kits { get; set; } = new();
    public List<string> FavoriteItems { get; set; } = new();
    public List<string> FavoriteVehicles { get; set; } = new();
    /// <summary>Saved containers for the Spawner's "Container" builder (#SpawnInventoryFullOf).</summary>
    public List<ContainerPreset> Containers { get; set; } = new();
    public List<HistoryEntry> History { get; set; } = new();
}

/// <summary>A container the game fills with stacks of <see cref="Items"/>: "#SpawnInventoryFullOf Container Option Items…".</summary>
public sealed class ContainerPreset
{
    /// <summary>Optional friendly name for the saved container; blank falls back to the item summary.</summary>
    public string Name { get; set; } = "";
    public string Container { get; set; } = "";
    /// <summary>The number after the container. What it does is unknown; 0 works.</summary>
    public string Option { get; set; } = "0";
    public List<string> Items { get; set; } = new();

    [JsonIgnore]
    public string Summary => Items.Count == 0 ? Container : $"{Container}: {string.Join(", ", Items)}";

    /// <summary>What the saved-container list shows: the name when set, otherwise the item summary.</summary>
    [JsonIgnore]
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Summary : Name.Trim();
}
