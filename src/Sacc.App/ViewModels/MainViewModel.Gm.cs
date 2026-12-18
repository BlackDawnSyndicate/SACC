using System.Collections;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using Sacc.App.Infrastructure;
using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.App.ViewModels;

/// <summary>One row of the GM panel: what to spawn and how many; its command spawns it at the right-clicked spot.</summary>
public sealed class GmActionViewModel : ObservableObject
{
    private readonly GmChoice _choice;
    private readonly Func<IReadOnlyList<string>> _types;

    public GmActionViewModel(GmSpawn.Action action, GmChoice choice, Func<IReadOnlyList<string>> types, ICommand spawn)
    {
        Action = action;
        _choice = choice;
        _types = types;
        SpawnCommand = spawn;
    }

    public GmSpawn.Action Action { get; }
    public string Label => Action.Label;
    public IReadOnlyList<string> Types => _types();
    /// <summary>Re-read the type list (kits change while SACC runs).</summary>
    public void RefreshTypes() => Raise(nameof(Types));
    public bool HasType => Action.Key == "kit" || (Action.TypeParam != null && Action.FixedType == null);
    public ICommand SpawnCommand { get; }

    public string Type
    {
        get => _choice.Type;
        set { if (_choice.Type == (value ?? "")) return; _choice.Type = value ?? ""; Raise(); Raise(nameof(MenuHeader)); }
    }

    public string Count
    {
        get => _choice.Count.ToString(CultureInfo.InvariantCulture);
        set
        {
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return;
            _choice.Count = Math.Clamp(n, 1, MainViewModel.GmMaxCount);
            Raise(); Raise(nameof(MenuHeader));
        }
    }

    public string MenuHeader => HasType
        ? $"{Label}: {(_choice.Type.Length > 0 ? _choice.Type : "(pick a type)")} ×{_choice.Count}"
        : $"{Label} ×{_choice.Count}";
}

/// <summary>The Map tab's GM panel: right-click a spot to spawn animals, NPCs, zombies, beepers, razors, cargo drops or a kit there.</summary>
public sealed partial class MainViewModel
{
    public const int GmMaxCount = 50;
    /// <summary>How far to look for a scum-map marker whose height can stand in for the ground's.</summary>
    private const double GmHeightSearchWorldUnits = 30_000; // 300 m

    private static readonly Dictionary<string, (string Type, int Count)> GmDefaults = new()
    {
        ["animals"] = ("BP_Wolf", 3),
        ["npcs"] = ("BP_Drifter_Lvl_3", 3),
        ["zombies"] = ("BP_Zombie_Military_Armored", 5),
        ["beepers"] = ("", 1),
        ["razors"] = ("", 1),
        ["cargo"] = ("", 1),
        ["vehicle"] = ("BPC_RIS", 1),
        ["kit"] = ("", 1),
    };

    private List<GmActionViewModel>? _gmActions;
    private string _gmHeightText = "";
    private Vec3? _gmSpot;

    public IReadOnlyList<GmActionViewModel> GmActions => _gmActions ??= BuildGmActions();

    /// <summary>Shown at the top of the right-click menu: where the spawn will happen and how high.</summary>
    public string GmHeightText { get => _gmHeightText; private set => Set(ref _gmHeightText, value); }

    private List<GmActionViewModel> BuildGmActions()
    {
        // Spawn codes come from the same SAH id table the kit importer uses.
        var codes = LoadSahItemMap().Values.ToList();
        List<string> After(string prefix) => codes
            .Where(c => c.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(c => c[prefix.Length..].Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToList();

        var spawn = new AsyncCommand(o => o is GmActionViewModel a ? GmSpawnAsync(a) : Task.CompletedTask, _ => _gmSpot != null);
        var actions = GmSpawn.Actions.Select(a =>
        {
            if (!Settings.Gm.TryGetValue(a.Key, out var choice))
            {
                var d = GmDefaults.GetValueOrDefault(a.Key, ("", 1));
                Settings.Gm[a.Key] = choice = new GmChoice { Type = d.Item1, Count = d.Item2 };
            }
            IReadOnlyList<string> fixedTypes = a.Key switch
            {
                "animals" => GmSpawn.Animals,
                "npcs" => After("#SpawnArmedNPC "),
                "zombies" => After("#spawnzombie "),
                "vehicle" => After("#spawnvehicle "),
                _ => Array.Empty<string>(),
            };
            Func<IReadOnlyList<string>> types = a.Key == "kit"
                ? () => Kits.Select(k => k.Label).Order(StringComparer.OrdinalIgnoreCase).ToList()
                : () => fixedTypes;
            return new GmActionViewModel(a, choice, types, spawn);
        }).ToList();
        Kits.CollectionChanged += (_, _) => actions.First(a => a.Action.Key == "kit").RefreshTypes();
        return actions;
    }

    /// <summary>Called whenever a map spot is picked: work out the spawn height for it.</summary>
    private void UpdateGmSpot()
    {
        if (MapPoint is not { } p) { _gmSpot = null; GmHeightText = ""; return; }
        string source;
        double z;
        _gmGuessLearned = false;
        if (Settings.GmUseSetHeight) { z = Settings.GmSetHeight; source = "set height"; }
        else if (TerrainGround(p) is { } tg)
        {
            z = tg.Z; source = tg.Source;
            _gmGuessLearned = true;
        }
        else if (LearnedGround(p, LearnedWinsWithin) is { } lg)
        {
            z = lg.Z; source = lg.Source;
            _gmGuessLearned = true;
        }
        else if (Settings.GmHeightFromMarkers && MapPointMarker?.Height is { } mh) { z = mh; source = $"from {MapPointMarker.Title}"; }
        else if (NearbyGround(p) is { } g) { z = g.Z; source = g.Source; }
        else if (EstimatedGround(p) is { } e) { z = e.Z; source = e.Source; }
        else { z = Settings.MapTeleportZ; source = "no map markers: the Map Z setting"; }
        if (Settings.GmHeightOffset != 0)
        {
            z += Settings.GmHeightOffset;
            source += FormattableString.Invariant($", {Settings.GmHeightOffset:+0;-0} offset");
        }
        _gmSpot = p with { Z = z };
        GmHeightText = FormattableString.Invariant($"Spawn at {Grid.KeypadName(p.X, p.Y)}, Z {z:0} ({source})");
    }

    public bool GmUseSetHeight { get => Settings.GmUseSetHeight; set { Settings.GmUseSetHeight = value; Raise(); UpdateGmSpot(); } }
    public string GmSetHeight { get => Num(Settings.GmSetHeight); set { if (TryNum(value, out var v)) { Settings.GmSetHeight = v; Raise(); UpdateGmSpot(); } } }
    public string GmHeightOffset { get => Num(Settings.GmHeightOffset); set { if (TryNum(value, out var v)) { Settings.GmHeightOffset = v; Raise(); UpdateGmSpot(); } } }
    public bool GmHeightFromLocations { get => Settings.GmHeightFromLocations; set { Settings.GmHeightFromLocations = value; Raise(); UpdateGmSpot(); } }
    /// <summary>DespawnLifetime (seconds) appended to GM NPC/zombie/animal/razor spawns; empty = omit it.</summary>
    public string GmDespawnLifetime { get => Settings.GmDespawnLifetime; set { Settings.GmDespawnLifetime = (value ?? "").Trim(); Raise(); Save(); } }

    private static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    private static bool TryNum(string? s, out double v) =>
        double.TryParse((s ?? "").Trim().Length == 0 ? "0" : s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);

    public bool GmHeightFromMarkers { get => Settings.GmHeightFromMarkers; set { Settings.GmHeightFromMarkers = value; Raise(); UpdateGmSpot(); } }
    public bool GmHeightFromMe { get => Settings.GmHeightFromMe; set { Settings.GmHeightFromMe = value; Raise(); UpdateGmSpot(); } }
    public bool GmHeightFromPlayers { get => Settings.GmHeightFromPlayers; set { Settings.GmHeightFromPlayers = value; Raise(); UpdateGmSpot(); } }
    public bool GmHeightFromVehicles { get => Settings.GmHeightFromVehicles; set { Settings.GmHeightFromVehicles = value; Raise(); UpdateGmSpot(); } }
    public bool GmHeightFromLearned { get => Settings.GmHeightFromLearned; set { Settings.GmHeightFromLearned = value; Raise(); UpdateGmSpot(); } }
    public bool GmHeightFromTerrain { get => Settings.GmHeightFromTerrain; set { Settings.GmHeightFromTerrain = value; Raise(); UpdateGmSpot(); } }

    // ---- terrain grid (terrain.scgh): the game's own landscape heights, produced by SCUM Modding Studio's `asset heights`

    private GroundGrid? _terrain;
    private bool _terrainTried;
    private bool _terrainIsBundled;
    private ICommand? _loadTerrain, _forgetTerrain;

    private GroundGrid? Terrain
    {
        get
        {
            if (_terrainTried) return _terrain;
            _terrainTried = true;
            try
            {
                var path = AppPaths.ActiveTerrain;
                if (File.Exists(path))
                {
                    _terrain = GroundGrid.Load(path);
                    _terrainIsBundled = !File.Exists(AppPaths.UserTerrain);
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException)
            {
                // A Git LFS pointer (a few lines of text) is the usual cause when the grid came from a source archive.
                var active = AppPaths.ActiveTerrain;
                var pointer = File.Exists(active) && new FileInfo(active).Length < 4096
                              && File.ReadAllText(active).StartsWith("version https://git-lfs", StringComparison.Ordinal);
                var detail = pointer
                    ? "the file is a Git LFS pointer, not terrain data. Run 'git lfs pull', or load a grid with Terrain: Load…"
                    : ex.Message;
                FileLog.Write("WARN", $"Terrain grid unreadable: {detail}");
            }
            return _terrain;
        }
    }

    public string GmTerrainLabel => Terrain is { } t
        ? FormattableString.Invariant($"Terrain grid: {t.Width}×{t.Height}, {t.CellSizeCm / 100:0.#} m cells{(_terrainIsBundled ? " (bundled)" : "")}")
        : "Terrain grid: none loaded";

    /// <summary>TacHUD warning while no terrain grid is readable: the altitude and terrain callouts need one, so say why they're quiet.</summary>
    public string TerrainGridStatus => Terrain is null
        ? "No terrain grid is loaded, so the altitude and terrain callouts can't fire. Load one from Map → GM spawn → Terrain: Load…"
        : "";

    /// <summary>The landscape grid's exact ground height, when a grid is loaded; the top source under a set height.</summary>
    private (double Z, string Source)? TerrainGround(Vec3 p)
    {
        if (!Settings.GmHeightFromTerrain || Terrain is not { } t || t.At(p.X, p.Y) is not { } z) return null;
        var lift = Settings.GmTerrainLiftCm;
        var source = lift != 0
            ? FormattableString.Invariant($"from the terrain grid, {lift / 100:+0.#;-0.#} m lift")
            : "from the terrain grid";
        return (z + lift, source);
    }

    /// <summary>Centimeters added to a terrain-grid height only, to center the landscape-vs-walkable bias (default +150).</summary>
    public string GmTerrainLift { get => Num(Settings.GmTerrainLiftCm); set { if (TryNum(value, out var v)) { Settings.GmTerrainLiftCm = v; Raise(); UpdateGmSpot(); } } }

    public ICommand LoadTerrainCommand => _loadTerrain ??= new RelayCommand(() =>
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Load a terrain height grid (.scgh)",
            Filter = "SCUM height grid (*.scgh)|*.scgh|All files (*.*)|*.*",
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var grid = GroundGrid.Load(dialog.FileName); // read it first, so a bad file never replaces a good one
            Directory.CreateDirectory(AppPaths.Root);
            if (!string.Equals(Path.GetFullPath(dialog.FileName), Path.GetFullPath(AppPaths.UserTerrain), StringComparison.OrdinalIgnoreCase))
                File.Copy(dialog.FileName, AppPaths.UserTerrain, overwrite: true);
            _terrain = grid;
            _terrainTried = true;
            _terrainIsBundled = false;
            Raise(nameof(GmTerrainLabel));
            Raise(nameof(TerrainGridStatus));
            Raise(nameof(HasTerrain));   // the LOS / viewshed tools gate on this
            ComputeLos(); ComputeViewshed();   // a NoTerrain result can now resolve
            UpdateGmSpot();
            Status = $"Loaded terrain grid: {grid.Width}×{grid.Height}, {grid.FilledCells:N0} cells with ground.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Status = $"Couldn't load that grid: {ex.Message}";
        }
    });

    public ICommand ForgetTerrainCommand => _forgetTerrain ??= new RelayCommand(() =>
    {
        if (Terrain == null) { Status = "No terrain grid is loaded."; return; }
        if (!File.Exists(AppPaths.UserTerrain))
        {
            Status = "This is the terrain grid bundled with SACC. Untick \"Ground height from terrain grid\" to stop using it.";
            return;
        }
        var hasBundled = File.Exists(AppPaths.BundledTerrain);
        if (!_confirm("Forget your loaded terrain grid? The copy in the data folder is deleted" +
                      (hasBundled ? ", and SACC falls back to the grid bundled with it." : "."))) return;
        try { File.Delete(AppPaths.UserTerrain); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Status = $"Couldn't delete the grid: {ex.Message}"; return; }
        _terrain = null;
        _terrainTried = false; // re-resolve on next use: picks up the bundled grid if there is one
        Raise(nameof(GmTerrainLabel));
        Raise(nameof(TerrainGridStatus));
        Raise(nameof(HasTerrain));   // the LOS / viewshed tools gate on this
        ComputeLos(); ComputeViewshed();   // results fall back to NoTerrain / empty
        UpdateGmSpot();
    });

    // ---- learned ground (ground.json): every climb that pins the ground down is kept, and later guesses use it

    /// <summary>A learned spot this close (30 m) beats every other source, and the climb starts just below it.</summary>
    private const double LearnedWinsWithin = 3000;
    /// <summary>Steps below a learned guess that the quick climb starts from.</summary>
    private const int LearnedQuickSteps = 3;

    private GroundMap? _ground;
    private bool _gmGuessLearned;
    private ICommand? _forgetGround;

    private GroundMap Ground
    {
        get
        {
            if (_ground != null) return _ground;
            try { _ground = JsonStore.LoadOrDefault<GroundMap>(AppPaths.Ground); }
            catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
            {
                FileLog.Write("WARN", $"Learned ground unreadable, starting empty: {ex.Message}");
                _ground = new GroundMap();
            }
            return _ground;
        }
    }

    public string GmLearnedLabel => $"Learned ground ({Ground.Samples.Count} spot{(Ground.Samples.Count == 1 ? "" : "s")} measured)";

    public ICommand ForgetGroundCommand => _forgetGround ??= new RelayCommand(() =>
    {
        if (Ground.Samples.Count == 0 || !_confirm($"Forget all {Ground.Samples.Count} learned ground height(s)?")) return;
        Ground.Samples.Clear();
        SaveGround();
        UpdateGmSpot();
    });

    private void SaveGround()
    {
        try { JsonStore.Save(AppPaths.Ground, Ground); }
        catch (IOException ex) { Status = $"Couldn't save learned ground: {ex.Message}"; }
        Raise(nameof(GmLearnedLabel));
    }

    private (double Z, string Source)? LearnedGround(Vec3 p, double within)
    {
        if (!Settings.GmHeightFromLearned || Ground.Nearest(p.X, p.Y, within, out var d) is not { } s) return null;
        return (s.Z, FormattableString.Invariant(
            $"learned ground {Sacc.Core.Units.FormatDistance(d / 100.0, Settings.DistanceUnit)} away, ±{(s.High - s.Low) / 200:0.#} m, measured {s.Hits}×"));
    }

    // ---- vehicles (#ListSpawnedVehicles): a map layer, and one of the GM height sources

    private ICommand? _refreshVehicles, _pasteVehicles;

    public string GmVehiclesLabel => _profile.VehiclesListedAt is { } at
        ? $"Nearest vehicle height ({_profile.Vehicles.Count}, listed {at:MMM d HH:mm})"
        : "Nearest vehicle height (list them under Layers → Vehicles)";

    /// <summary>The vehicles the map draws: all of them, or those whose ID starts with <see cref="MapVehicleIdFilter"/>.
    /// Shares the list the Vehicles bar binds to (<see cref="VehicleItems"/>) so both show the same vehicles.</summary>
    public IReadOnlyList<VehicleRecord> MapVehicles => _mapVehicleIdFilter.Length == 0
        ? VehicleItems
        : VehicleItems.Where(v => v.Id.StartsWith(_mapVehicleIdFilter, StringComparison.OrdinalIgnoreCase)).ToList();

    private string _mapVehicleIdFilter = "";
    /// <summary>Car ID typed in the Vehicles layer; narrows the map as you type and centres on the car once one is left.</summary>
    public string MapVehicleIdFilter
    {
        get => _mapVehicleIdFilter;
        set
        {
            if (!Set(ref _mapVehicleIdFilter, (value ?? "").Trim())) return;
            var shown = MapVehicles;
            Raise(nameof(MapVehiclesLabel));
            VehiclesView.Refresh();   // the Vehicles bar list narrows with the same Car ID filter as the map
            if (_mapVehicleIdFilter.Length > 0) MapShowVehicles = true;
            MapChanged?.Invoke();
            if (_mapVehicleIdFilter.Length > 0 && shown.Count == 1) MapGoRequested?.Invoke(shown[0].Location, 4);
        }
    }

    private bool _mapShowVehicles;
    public bool MapShowVehicles { get => _mapShowVehicles; set { if (Set(ref _mapShowVehicles, value)) MapChanged?.Invoke(); } }

    public string MapVehiclesLabel => _mapVehicleIdFilter.Length == 0
        ? $"Vehicles ({_profile.Vehicles.Count})"
        : $"Vehicles ({MapVehicles.Count} of {_profile.Vehicles.Count})";
    public string MapVehiclesTip => _profile.VehiclesListedAt is { } at
        ? $"Spawned vehicles from the #ListSpawnedVehicles output read {at:MMM d HH:mm}"
        : "No #ListSpawnedVehicles output read yet: press Refresh, or Paste output you copied";

    public ICommand RefreshVehiclesCommand => _refreshVehicles ??= new AsyncCommand(async () =>
    {
        var def = _catalog.Find("list-spawned-vehicles-copy");
        if (def == null) { Status = "The command catalog has no 'list-spawned-vehicles-copy' entry."; return; }
        if (await CaptureAsync(def.Template) is { } output) ReplaceVehicles(output);
    });

    public ICommand PasteVehiclesCommand => _pasteVehicles ??= new RelayCommand(() =>
    {
        var text = Sacc.App.Game.GameLink.TryGetClipboardText();
        if (string.IsNullOrWhiteSpace(text)) { Status = "Clipboard is empty. Copy the #ListSpawnedVehicles output first."; return; }
        ReplaceVehicles(text);
    });

    private void ReplaceVehicles(string text)
    {
        var parsed = Parsing.ParseVehicleList(text);
        if (parsed.Count == 0) { Status = "No vehicle locations (X= Y= Z=) found in that text."; return; }
        _profile.Vehicles = parsed;
        _profile.VehiclesListedAt = DateTime.Now;
        RecordVehicles(parsed);
        RebuildVehicleItems();   // refresh the Vehicles bar list to match
        Raise(nameof(GmVehiclesLabel));
        Raise(nameof(MapVehiclesLabel));
        Raise(nameof(MapVehiclesTip));
        MapShowVehicles = true;
        MapChanged?.Invoke();
        UpdateGmSpot();
        Status = $"Read {parsed.Count} vehicle position(s).";
        Save();
    }

    /// <summary>
    /// Ground height near a spot, from whichever enabled source is closest within 300 m: the
    /// nearest scum-map marker, your own last known position (Settings → your SteamID64), or
    /// the nearest player's last known position. Old positions are fine: the ground hasn't moved.
    /// </summary>
    private (double Z, string Source)? NearbyGround(Vec3 p)
    {
        (double Z, string Source)? best = null;
        var bestDist = GmHeightSearchWorldUnits;

        if (Settings.GmHeightFromMarkers && _map != null)
        {
            var projection = new MapProjection(_map.Template.Settings);
            var (mx, my) = projection.ToMap(p.X, p.Y);
            var (ex, _) = projection.ToMap(p.X + GmHeightSearchWorldUnits, p.Y);
            var unitsPerMap = GmHeightSearchWorldUnits / Math.Abs(ex - mx);
            if (GmSpawn.NearbyHeight(_map.Markers, mx, my, Math.Abs(ex - mx), out var d) is { } h)
            {
                best = (h, "from the nearest map marker");
                bestDist = d * unitsPerMap;
            }
        }

        var myId = Settings.MySteamId.Trim();
        foreach (var pl in Players)
        {
            if (pl.Location is not { } loc) continue;
            var mine = myId.Length > 0 && pl.SteamId == myId;
            if (mine ? !Settings.GmHeightFromMe : !Settings.GmHeightFromPlayers) continue;
            var d = Math.Sqrt((loc.X - p.X) * (loc.X - p.X) + (loc.Y - p.Y) * (loc.Y - p.Y));
            if (d > bestDist) continue;
            bestDist = d;
            var who = mine ? "your position" : $"{(string.IsNullOrWhiteSpace(pl.Nickname) ? pl.SteamId : pl.Nickname)}'s position";
            best = (loc.Z, FormattableString.Invariant($"from {who} {Sacc.Core.Units.FormatDistance(d / 100.0, Settings.DistanceUnit)} away, seen {pl.LastSeen:MMM d HH:mm}"));
        }

        if (Settings.GmHeightFromLocations)
            foreach (var b in Bookmarks)
            {
                var d = Math.Sqrt((b.X - p.X) * (b.X - p.X) + (b.Y - p.Y) * (b.Y - p.Y));
                if (d > bestDist) continue;
                bestDist = d;
                best = (b.Z, FormattableString.Invariant($"from saved location '{b.Name}' {Sacc.Core.Units.FormatDistance(d / 100.0, Settings.DistanceUnit)} away"));
            }

        if (Settings.GmHeightFromVehicles)
            foreach (var v in _profile.Vehicles)
            {
                var loc = v.Location;
                var d = Math.Sqrt((loc.X - p.X) * (loc.X - p.X) + (loc.Y - p.Y) * (loc.Y - p.Y));
                if (d > bestDist) continue;
                bestDist = d;
                best = (loc.Z, FormattableString.Invariant($"from vehicle {(v.Code.Length > 0 ? v.Code : v.Id)} {Sacc.Core.Units.FormatDistance(d / 100.0, Settings.DistanceUnit)} away"));
            }

        // Past 30 m a learned spot is just another nearby height, like the rest.
        if (Settings.GmHeightFromLearned && Ground.Nearest(p.X, p.Y, bestDist, out var ld) is not null)
            best = LearnedGround(p, ld);
        return best;
    }

    /// <summary>Nothing within 300 m: estimate from the nearest map markers with a height, however far.</summary>
    private (double Z, string Source)? EstimatedGround(Vec3 p)
    {
        if (_map == null) return null;
        var projection = new MapProjection(_map.Template.Settings);
        var (mx, my) = projection.ToMap(p.X, p.Y);
        var (ex, _) = projection.ToMap(p.X + 100, p.Y);
        var mapUnitsPerMetre = Math.Abs(ex - mx);
        if (GmSpawn.EstimateHeight(_map.Markers, mx, my, out var farthest) is not { } h) return null;
        return (h, FormattableString.Invariant($"estimated from the 6 nearest map markers, up to {Sacc.Core.Units.FormatDistance(farthest / mapUnitsPerMetre, Settings.DistanceUnit)} away"));
    }

    private async Task GmSpawnAsync(GmActionViewModel a)
    {
        if (_gmSpot is not { } at) return;
        var count = int.Parse(a.Count, CultureInfo.InvariantCulture);
        List<string> lines;
        var note = "";

        if (a.Action.Key == "kit")
        {
            var kit = Kits.FirstOrDefault(k => k.Label == a.Type) ?? Kits.FirstOrDefault(k => k.Name == a.Type);
            if (kit == null) { Status = "Pick a kit in the GM panel first."; return; }
            var kitLines = KitLines(kit, out var skipped);
            if (kitLines == null) return;
            if (await SpotGroundAsync(at, _gmGuessLearned) is not { } spot) return;
            at = at with { Z = spot.Z };
            note += spot.Note;
            var placed = GmSpawn.KitAt(kitLines, at, out var notPlaced);
            lines = Enumerable.Repeat(placed, count).SelectMany(l => l).ToList();
            if (notPlaced > 0) note += $" {notPlaced} kit line(s) that aren't #SpawnItem will happen at you, not the spot.";
            if (skipped > 0) note += $" {skipped} unresolved item(s) left out.";
        }
        else
        {
            if (a.HasType && string.IsNullOrWhiteSpace(a.Type)) { Status = $"Pick a type for {a.Label} in the GM panel first."; return; }
            var def = _catalog.Find(a.Action.CatalogId);
            if (def == null) { Status = $"The command catalog has no '{a.Action.CatalogId}' entry."; return; }
            if (a.Action.GroundChecked && Settings.GmFindGround) { await GmClimbAsync(a.Action, a.Type, a.Label, def, count, at, _gmGuessLearned); return; }
            var r = GmSpawn.Render(def, a.Action, a.Type, count, at, Settings.GmDespawnLifetime);
            if (!r.Ok) { Status = $"{a.Label}: {string.Join("  ", r.Errors)}"; return; }
            lines = r.Text.Split('\n').ToList();
        }

        if (lines.Count == 0) { Status = "Nothing to spawn."; return; }
        await ExecuteAsync(lines);
        Status += note;
    }

    public bool GmFindGround { get => Settings.GmFindGround; set { Settings.GmFindGround = value; Raise(); Save(); } }

    /// <summary>
    /// Ground-checked spawns (NPC squads, zombie groups, beepers) climb to the surface: send the spawn from below the height
    /// guess upwards, step by step. The game refuses every step with no ground near it, which costs
    /// nothing, and the first step it accepts is within one step of the ground, so the squad lands on it
    /// instead of dropping from up to 30 m. See spikes/npc-spawn-ground.
    /// </summary>
    /// <returns>How many the game accepted; -1 if the send failed or was stopped.</returns>
    private async Task<int> GmClimbAsync(GmSpawn.Action action, string type, string label, CommandDef def, int count, Vec3 at, bool learnedGuess)
    {
        // The guess without the height offset: the climb finds the surface itself.
        var guess = at.Z - Settings.GmHeightOffset;
        // A guess from measured ground is usually right to a step: try just around it before the full climb.
        var heights = GmSpawn.ClimbPlan(guess, Settings.GmClimbRange, Settings.GmClimbStep, learnedGuess ? LearnedQuickSteps : 0);
        var lines = new List<string>();
        foreach (var z in heights)
        {
            var r = GmSpawn.Render(def, action, type, count, at with { Z = z }, Settings.GmDespawnLifetime);
            if (!r.Ok) { Status = $"{label}: {string.Join("  ", r.Errors)}"; return -1; }
            lines.Add(r.Text);
        }
        var range = Settings.GmClimbRange;
        var plan = FormattableString.Invariant(
            $"Z {guess - range:0} to {guess + range:0}, then up to {guess + 4 * range:0}, then {guess - 4 * range:0} to {guess - range:0}, in {Settings.GmClimbStep:0} cm steps");

        if (Settings.DryRun)
        {
            foreach (var l in lines) Record(l, "dry run (climb)");
            Status = $"Dry run: {label} would climb up to {lines.Count} steps ({plan}), stopping at the first one the game accepts. Guess: {GmHeightText}. Nothing sent.";
            return 0;
        }

        var log = AppPaths.ScumClientLog;
        if (!File.Exists(log)) { Status = $"Can't find the ground without SCUM's log ({log}). Turn off Find ground, or start SCUM once."; return -1; }

        long seen = new FileInfo(log).Length;
        var stoppedAt = -1;
        // The game refuses once per NPC or zombie, and a group spread around the spot can be partly refused.
        // Then only the refused ones go on to the next step (when the command has a count to lower).
        var remaining = count;
        var partly = new List<string>();
        var firstAccepted = -1;
        var ok = await GuardedAsync(async ct =>
        {
            stoppedAt = await _game.SendUntilAsync(Settings, lines, async (i, token) =>
            {
                // A refusal shows up in the log almost at once; silence for the whole wait means it spawned.
                var refusals = 0;
                for (var waited = 0; waited < Settings.GmClimbWaitMs; waited += 150)
                {
                    var length = new FileInfo(log).Length;
                    if (length < seen) seen = 0; // the game restarted with a new log
                    if (length > seen)
                    {
                        refusals += GmSpawn.CountRefusals(await ReadSharedAsync(log, seen));
                        seen = length;
                        if (refusals >= remaining) break;
                    }
                    await Task.Delay(150, token);
                }
                if (refusals < remaining && firstAccepted < 0) firstAccepted = i;
                if (refusals == 0) { Record(lines[i], "sent"); return true; }
                if (refusals >= remaining || action.CountParam == null) { Record(lines[i], "refused (no ground near)"); return false; }

                Record(lines[i], $"{remaining - refusals} of {remaining} spawned, {refusals} refused");
                partly.Add(FormattableString.Invariant($"{remaining - refusals} at Z {heights[i]:0}"));
                remaining = refusals;
                for (var j = i + 1; j < lines.Count; j++)
                    lines[j] = GmSpawn.Render(def, action, type, remaining, at with { Z = heights[j] }).Text;
                return false;
            }, _ownWindow(), ct);
        });
        if (!ok) return -1;

        // The first step anything spawned at, right after a refused step below it, pins the ground to one step.
        var learned = "";
        if (firstAccepted > 0 && GroundMap.FromClimb(at.X, at.Y, heights[firstAccepted - 1], heights[firstAccepted],
                Math.Max(50, Math.Abs(Settings.GmClimbStep)), action.Key, DateTime.Now) is { } sample)
        {
            var s = Ground.Add(sample);
            SaveGround();
            learned = FormattableString.Invariant($" Learned the ground here: Z {s.Z:0} ±{(s.High - s.Low) / 200:0.#} m.");
        }
        UpdateGmSpot();

        var earlier = partly.Count > 0 ? $" ({string.Join(", ", partly)} before that)" : "";
        Status = stoppedAt >= 0
            ? FormattableString.Invariant($"{label}: {remaining} spawned at Z {heights[stoppedAt]:0} after {stoppedAt} refused step(s){earlier}: the ground is within about 3 m below that.")
            : partly.Count > 0
                ? $"{label}: {string.Join(", ", partly)}; the game refused the other {remaining} at every step ({plan})."
                : $"{label}: the game refused every step ({plan}). The ground is further from the height guess ({GmHeightText}); widen the climb range or set a height.";
        Status += learned;
        return stoppedAt >= 0 ? count : count - remaining;
    }

    public bool GmSpotItems { get => Settings.GmSpotItems; set { Settings.GmSpotItems = value; Raise(); Save(); } }

    public string GmSpotterItem
    {
        get => Settings.GmSpotterItem;
        set { Settings.GmSpotterItem = (value ?? "").Trim(); Raise(); Save(); }
    }

    /// <summary>Where the gear goes after the spotter climb. <paramref name="RockSpawned"/>: a spotter is in the world (for cleanup).</summary>
    private sealed record SpotResult(double Z, bool Found, bool RockSpawned, string Note);

    /// <summary>
    /// Items have no ground check of their own that SACC can see, so a spotter goes first: a rock climbs from below
    /// the height guess like an NPC squad, and the first step the game answers "Spawned" (right after a refused one)
    /// is where the gear goes. If the rock spawns at the very first step, nothing showed where the ground is, so the
    /// gear keeps the height guess. Null = the send failed or was stopped.
    /// </summary>
    private async Task<SpotResult?> SpotGroundAsync(Vec3 at, bool learnedGuess)
    {
        var rock = Settings.GmSpotterItem.Trim();
        if (!Settings.GmSpotItems || rock.Length == 0) return new SpotResult(at.Z, false, false, "");
        var def = _catalog.Find(ItemAction.CatalogId);
        if (def == null) { Status = $"The command catalog has no '{ItemAction.CatalogId}' entry."; return null; }

        var guess = at.Z - Settings.GmHeightOffset;
        var heights = GmSpawn.ClimbPlan(guess, Settings.GmClimbRange, Settings.GmClimbStep, learnedGuess ? LearnedQuickSteps : 0);
        var lines = new List<string>();
        foreach (var z in heights)
        {
            var r = GmSpawn.Render(def, ItemAction, rock, 1, at with { Z = z });
            if (!r.Ok) { Status = $"Spotter {rock}: {string.Join("  ", r.Errors)}"; return null; }
            lines.Add(r.Text);
        }

        if (Settings.DryRun)
        {
            foreach (var l in lines) Record(l, "dry run (spotter climb)");
            return new SpotResult(at.Z, false, false, $" A {rock} would climb first (up to {lines.Count} steps) and the gear would go where it spawns.");
        }

        var log = AppPaths.ScumClientLog;
        if (!File.Exists(log)) return new SpotResult(at.Z, false, false, $" No SCUM log ({log}), so no spotter: the gear went at the height guess.");

        long seen = new FileInfo(log).Length;
        var stoppedAt = -1;
        var refused = new bool[lines.Count];
        var notAllowed = false;
        var ok = await GuardedAsync(async ct =>
        {
            stoppedAt = await _game.SendUntilAsync(Settings, lines, async (i, token) =>
            {
                // An item answers either way: "Spawned X." or a refusal. Wait for whichever comes.
                var replies = default(MissionEngine.Replies);
                for (var waited = 0; waited < Settings.GmClimbWaitMs; waited += 150)
                {
                    var length = new FileInfo(log).Length;
                    if (length < seen) seen = 0;
                    if (length > seen)
                    {
                        var r = MissionEngine.ReadReplies(await ReadSharedAsync(log, seen));
                        seen = length;
                        replies = new MissionEngine.Replies(replies.Spawned + r.Spawned, replies.Refused + r.Refused, replies.NotAllowed + r.NotAllowed);
                        if (replies.Spawned > 0 || replies.Refused > 0 || replies.NotAllowed > 0) break;
                    }
                    await Task.Delay(150, token);
                }
                if (replies.Spawned > 0) { Record(lines[i], "spotter spawned"); return true; }
                // Not allowed would be refused at every height: stop instead of sending the whole climb.
                if (replies.NotAllowed > 0) { Record(lines[i], "spotter not allowed"); notAllowed = true; return true; }
                refused[i] = replies.Refused > 0;
                Record(lines[i], refused[i] ? "spotter refused (no ground near)" : "spotter: no answer");
                return false;
            }, _ownWindow(), ct);
        });
        if (notAllowed) return new SpotResult(at.Z, false, false, $" The game won't spawn {rock}, so no spotter: the gear went at the height guess. Pick another spotter item.");
        if (!ok) return null;

        if (stoppedAt < 0)
            return new SpotResult(at.Z, false, false, $" The spotter {rock} got no \"Spawned\" at any step, so the gear went at the height guess.");
        if (GmSpawn.SpotterGround(heights, refused, stoppedAt) is not { } ground)
            return new SpotResult(at.Z, false, true, FormattableString.Invariant(
                $" The spotter {rock} spawned at Z {heights[stoppedAt]:0} with no refused step just below it, which doesn't show where the ground is, so the gear went at the height guess."));
        return new SpotResult(ground, true, true, FormattableString.Invariant(
            $" Spotter {rock} spawned at Z {heights[stoppedAt]:0} after {stoppedAt} refused step(s); the gear went there."));
    }
}
