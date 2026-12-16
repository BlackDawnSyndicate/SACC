using System.IO;

namespace Sacc.App.Infrastructure;

public static class AppPaths
{
    /// <summary>Player edition (PNUT-SACC): the map/minimap navigation app with no admin tools. Turned on by the
    /// SACC_PLAYER env var or a --player launch argument. Admin SACC is the default.</summary>
    public static bool IsPlayerEdition { get; } =
        Environment.GetEnvironmentVariable("SACC_PLAYER") is { Length: > 0 }
        || Environment.GetCommandLineArgs().Any(a => a.Equals("--player", StringComparison.OrdinalIgnoreCase));

    /// <summary>SACC_DATA_DIR redirects all state (profile, log, catalog copy), e.g. for test runs. The player edition
    /// keeps its own "PNUT-SACC" folder so it never clobbers an admin SACC install's profile.</summary>
    public static string Root { get; } =
        Environment.GetEnvironmentVariable("SACC_DATA_DIR") is { Length: > 0 } dir
            ? dir
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                           IsPlayerEdition ? "PNUT-SACC" : "SACC");

    /// <summary>Dev tooling (set the SACC_DEV env var to any value) exposes authoring UI — e.g. the hand-editable
    /// Water layer — that players don't see. The finalized data is bundled; editing it is a dev-only activity.</summary>
    public static bool DevMode { get; } = Environment.GetEnvironmentVariable("SACC_DEV") is { Length: > 0 };

    public static string Profile => Path.Combine(Root, "profile.json");
    public static string Log => Path.Combine(Root, "sacc.log");
    /// <summary>Ground heights learned from GM spawn climbs; kept apart from the profile so it can be shared.</summary>
    public static string Ground => Path.Combine(Root, "ground.json");
    /// <summary>Tracked player positions, appended to while tracking is on.</summary>
    public static string Tracks => Path.Combine(Root, "tracks.csv");
    /// <summary>The collection historian: every entity SACC observes, appended as JSON Lines (the general
    /// successor to <see cref="Tracks"/>). Edition-scoped by what the app can see.</summary>
    public static string Observations => Path.Combine(Root, "observations.jsonl");

    /// <summary>Your own landscape height grid (.scgh), written by GM spawn → Load…; overrides any bundled grid.</summary>
    public static string UserTerrain => Path.Combine(Root, "terrain.scgh");
    /// <summary>A terrain grid shipped with SACC in data\terrain\ (optional), used when you haven't loaded your own.</summary>
    public static string BundledTerrain => Path.Combine(AppContext.BaseDirectory, "data", "terrain", "terrain.scgh");
    /// <summary>The grid SACC actually uses: your own if present, else the bundled one. The returned path may not exist.</summary>
    public static string ActiveTerrain => File.Exists(UserTerrain) ? UserTerrain : BundledTerrain;

    /// <summary>Your own map overlays (map-features.json), loaded in the Map tab; overrides any bundled one.</summary>
    public static string UserMapFeatures => Path.Combine(Root, "map-features.json");
    /// <summary>Map overlays shipped with SACC in data\mapfeatures\ (optional), used when you haven't loaded your own.</summary>
    public static string BundledMapFeatures => Path.Combine(AppContext.BaseDirectory, "data", "mapfeatures", "map-features.json");
    /// <summary>The overlays SACC actually uses: your own if present, else the bundled one. The returned path may not exist.</summary>
    public static string ActiveMapFeatures => File.Exists(UserMapFeatures) ? UserMapFeatures : BundledMapFeatures;

    /// <summary>Your hand-edited water overlay (water-overlay.geojson), saved by the Map tab's water editor; overrides the bundled seed.</summary>
    public static string UserWaterOverlay => Path.Combine(Root, "water-overlay.geojson");
    /// <summary>The traced water overlay shipped with SACC in data\mapfeatures\, the seed the editor starts from.</summary>
    public static string BundledWaterOverlay => Path.Combine(AppContext.BaseDirectory, "data", "mapfeatures", "water-overlay.geojson");
    /// <summary>The water overlay SACC actually uses: your edited copy if present, else the bundled seed. The returned path may not exist.</summary>
    public static string ActiveWaterOverlay => File.Exists(UserWaterOverlay) ? UserWaterOverlay : BundledWaterOverlay;

    /// <summary>Your own hand-drawn map annotations (annotations.geojson), saved per edition by the Map tab's Annotate
    /// tool. There is no bundled seed — the layer starts empty and is yours to draw.</summary>
    public static string UserAnnotations => Path.Combine(Root, "annotations.geojson");

    /// <summary>The user's editable catalog, created on demand from the bundled one.</summary>
    public static string UserCatalog => Path.Combine(Root, "commands.json");
    public static string BundledCatalog => Path.Combine(AppContext.BaseDirectory, "data", "commands.json");

    public static string ActiveCatalog => File.Exists(UserCatalog) ? UserCatalog : BundledCatalog;

    /// <summary>Console commands you define yourself (Developer Options → Console → New custom command). Kept apart from
    /// commands.json so catalog syncs never touch them.</summary>
    public static string UserCustomCommands => Path.Combine(Root, "custom-commands.json");

    /// <summary>SAH item id → spawn code table used to import SAH packs; a copy in the data folder overrides the bundled one.</summary>
    public static string ActiveSahItemMap =>
        File.Exists(Path.Combine(Root, "sah-item-ids.json"))
            ? Path.Combine(Root, "sah-item-ids.json")
            : Path.Combine(AppContext.BaseDirectory, "data", "sah-item-ids.json");

    /// <summary>The game's #ListItems list; Spawner → Refresh from game writes a newer copy to the data folder.</summary>
    public static string UserGameItems => Path.Combine(Root, "game-items.json");
    public static string ActiveGameItems =>
        File.Exists(UserGameItems) ? UserGameItems : Path.Combine(AppContext.BaseDirectory, "data", "game-items.json");

    /// <summary>Per-item metadata (weight, size, rarity, trader prices, fame, DLC, description); your copy overrides any bundled one.</summary>
    public static string UserItemMeta => Path.Combine(Root, "game-item-meta.json");
    public static string BundledItemMeta => Path.Combine(AppContext.BaseDirectory, "data", "game-item-meta.json");
    /// <summary>The metadata SACC actually uses: your own if present, else the bundled one. The returned path may not exist.</summary>
    public static string ActiveItemMeta => File.Exists(UserItemMeta) ? UserItemMeta : BundledItemMeta;

    /// <summary>The fishing map's species data (water type, size, hourly activity), mined from the base game; your copy overrides the bundled one.</summary>
    public static string UserFishData => Path.Combine(Root, "fish.json");
    public static string BundledFishData => Path.Combine(AppContext.BaseDirectory, "data", "fish", "fish.json");
    /// <summary>The fish data SACC actually uses: your own if present, else the bundled one. The returned path may not exist.</summary>
    public static string ActiveFishData => File.Exists(UserFishData) ? UserFishData : BundledFishData;

    /// <summary>Flight-mode callout sounds. Your own WAVs in %LocalAppData%\SACC\flight\ override the bundled set in data\flight\.</summary>
    public static string UserFlightDir => Path.Combine(Root, "flight");
    public static string BundledFlightDir => Path.Combine(AppContext.BaseDirectory, "data", "flight");
    /// <summary>The path for a named flight clip (e.g. "warble.wav"): your copy if present, else the bundled one. May not exist.</summary>
    public static string FlightClip(string file)
    {
        var user = Path.Combine(UserFlightDir, file);
        return File.Exists(user) ? user : Path.Combine(BundledFlightDir, file);
    }

    /// <summary>Location-sharing alert chimes. Your own WAVs in %LocalAppData%\SACC\events\ override the bundled set in data\events\.</summary>
    public static string UserEventsDir => Path.Combine(Root, "events");
    public static string BundledEventsDir => Path.Combine(AppContext.BaseDirectory, "data", "events");
    /// <summary>The path for a named event chime (e.g. "online.wav"): your copy if present, else the bundled one. May not exist.</summary>
    public static string EventClip(string file)
    {
        var user = Path.Combine(UserEventsDir, file);
        return File.Exists(user) ? user : Path.Combine(BundledEventsDir, file);
    }

    /// <summary>SCUM's client log, where #ListItems output ends up.</summary>
    public static string ScumClientLog =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SCUM", "Saved", "Logs", "SCUM.log");

    /// <summary>SCUM's keybind config, where the copy-location action's key lives (read-only; SACC never writes it).</summary>
    public static string ScumInputConfig =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SCUM", "Saved", "Config", "WindowsNoEditor", "Input.ini");
}

public static class FileLog
{
    private static readonly object Lock = new();

    /// <summary>Roll the log once it passes this size (S-003: append-stores stay bounded). We keep the current
    /// file plus one previous one (sacc.log.old), so on-disk log growth is capped at roughly twice this.</summary>
    private const long MaxBytes = 5 * 1024 * 1024;

    public static void Write(string level, string message)
    {
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(AppPaths.Root);
                RollIfTooBig();
                File.AppendAllText(AppPaths.Log, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}|{level}|{message}{Environment.NewLine}");
            }
        }
        catch (IOException) { /* logging must never take the app down */ }
    }

    // Once sacc.log passes MaxBytes, move it to sacc.log.old (replacing any previous .old) and start a fresh
    // sacc.log. That keeps at most two log files, so the log can't grow without bound.
    private static void RollIfTooBig()
    {
        try
        {
            var info = new FileInfo(AppPaths.Log);
            if (!info.Exists || info.Length < MaxBytes) return;
            var old = AppPaths.Log + ".old";
            File.Delete(old);              // no-op when it isn't there
            File.Move(AppPaths.Log, old);
        }
        catch (IOException) { /* a locked file just means we skip the roll this time */ }
    }
}
