using System.Collections.Specialized;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sacc.Core;
using Sacc.Core.Intel;
using Sacc.Core.Model;

namespace Sacc.App.Map;

/// <summary>
/// A lightweight slippy map in the same space as scum-map.com's Leaflet map: map units
/// (0..320 both ways, y down), and at zoom z one map unit is 2^z pixels. Draws tiles from
/// <see cref="MapDataService"/>, then markers, saved locations and players on top.
/// </summary>
public sealed partial class MapView : FrameworkElement
{
    public MapDataService? Data { get; set; }

    private MapTemplate? _template;
    private MapProjection? _projection;
    private string? _tileTemplate;

    /// <summary>One entry in the base-map stack: a tile layer (<see cref="TileUrl"/> set) or the temperature
    /// overlay (<see cref="Temperature"/> true), drawn at <see cref="Opacity"/> (0..1).</summary>
    public readonly record struct MapRenderLayer(string? TileUrl, bool Temperature, double Opacity);

    /// <summary>The base-map stack, bottom-first (index 0 drawn first/underneath). Empty = fall back to the single
    /// <see cref="SetMap"/> tile template plus the <see cref="ShowTemperature"/> overlay (used by the minimap/mission).</summary>
    public IReadOnlyList<MapRenderLayer> BaseLayers
    {
        get => _baseLayers;
        set { _baseLayers = value ?? Array.Empty<MapRenderLayer>(); InvalidateVisual(); }
    }
    private IReadOnlyList<MapRenderLayer> _baseLayers = Array.Empty<MapRenderLayer>();
    private double _zoom = 1.5, _cx = 160, _cy = 160;
    private Point? _dragStart;
    private (double X, double Y) _dragCenter;
    private bool _dragged;

    private static readonly Brush Background = Frozen(new SolidColorBrush(Color.FromRgb(0x14, 0x1B, 0x1F)));
    private static readonly Brush PlaceholderFill = Frozen(new SolidColorBrush(Color.FromRgb(0x1F, 0x2A, 0x30)));
    private static readonly Pen MarkerOutline = Frozen(new Pen(Brushes.Black, 1));
    private static readonly Brush PlayerFill = Frozen(new SolidColorBrush(Color.FromRgb(0x4C, 0xFF, 0x7A)));
    private static readonly Brush OfflineFill = Frozen(new SolidColorBrush(Color.FromRgb(0xB0, 0xB0, 0xB0)));
    private static readonly Brush FlagFill = Frozen(new SolidColorBrush(Color.FromRgb(0xE8, 0x3A, 0x3A)));
    private static readonly Pen FlagPole = Frozen(new Pen(Brushes.Black, 2));
    private static readonly Brush VehicleFill = Frozen(new SolidColorBrush(Color.FromRgb(0x2E, 0xA8, 0xE0)));
    private static readonly Brush BookmarkFill = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xA0, 0x2E)));
    private static readonly Brush LabelBack = Frozen(new SolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0)));
    private static readonly Pen SelfOutline = Frozen(new Pen(Brushes.White, 2));
    private static readonly Pen SelectedRing = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xD7, 0x00)), 2.5));
    private static readonly Brush SelfFill = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x30, 0x30)));
    private static readonly Pen SelfCross = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xF0, 0xFF, 0x30, 0x30)), 1.5));
    // Range-ring gradient: green at the innermost (closest) ring through amber to red at the outermost. Prebuilt and
    // frozen so OnRender allocates nothing (S-001); each ring picks the pen nearest its distance fraction.
    private static readonly Pen[] RangeRingPens = BuildRangeRingPens();
    private static readonly Typeface LabelFace = new("Segoe UI");
    private readonly Dictionary<string, Brush> _brushes = new();

    public IReadOnlyList<MapMarker> Markers { get => _markers; set { _markers = value ?? Array.Empty<MapMarker>(); InvalidateVisual(); } }
    private IReadOnlyList<MapMarker> _markers = Array.Empty<MapMarker>();

    public IReadOnlyDictionary<int, MapCategory> Categories { get; set; } = new Dictionary<int, MapCategory>();

    public IEnumerable<PlayerRecord>? Players { get => _players; set { Rebind(ref _players, value); } }
    private IEnumerable<PlayerRecord>? _players;

    /// <summary>The globally selected player, drawn with a highlight ring; null = none.</summary>
    public PlayerRecord? SelectedPlayer { get => _selectedPlayer; set { _selectedPlayer = value; InvalidateVisual(); } }
    private PlayerRecord? _selectedPlayer;

    /// <summary>Raised when a player dot is clicked (select) or double-clicked (activate — open details).</summary>
    public event Action<PlayerRecord>? PlayerSelected;
    public event Action<PlayerRecord>? PlayerActivated;

    public IEnumerable<Bookmark>? Bookmarks { get => _bookmarks; set { Rebind(ref _bookmarks, value); } }
    private IEnumerable<Bookmark>? _bookmarks;

    public IEnumerable<FlagRecord>? Flags { get => _flags; set { Rebind(ref _flags, value); } }
    private IEnumerable<FlagRecord>? _flags;

    /// <summary>When the last #ListPlayers was read; players seen then count as online.</summary>
    public DateTime? PlayersListedAt { get => _listedAt; set { _listedAt = value; InvalidateVisual(); } }
    private DateTime? _listedAt;

    /// <summary>When set, player and friend markers are dimmed by how long ago they were last seen (the
    /// temporal fresh-vs-historic cue). Null leaves every marker at full opacity. The profile supplies "now".</summary>
    public AgeFade? MarkerAgeFade { get => _markerAgeFade; set { _markerAgeFade = value; InvalidateVisual(); } }
    private AgeFade? _markerAgeFade;

    /// <summary>When true, the live player/vehicle/flag/friend markers are hidden and replaced by a historic
    /// snapshot (<see cref="HistoricSnapshot"/>) drawn as of <see cref="HistoricAsOf"/> — the time-slider replay.</summary>
    public bool HistoricMode { get => _historicMode; set { if (_historicMode == value) return; _historicMode = value; InvalidateVisual(); } }
    private bool _historicMode;

    /// <summary>The as-of time the historic snapshot represents; also the reference "now" for age-fade while historic.</summary>
    public DateTime HistoricAsOf { get => _historicAsOf; set { _historicAsOf = value; InvalidateVisual(); } }
    private DateTime _historicAsOf;

    /// <summary>The entities as last known as of <see cref="HistoricAsOf"/> (one per entity); drawn when historic.</summary>
    public IReadOnlyList<Observation>? HistoricSnapshot { get => _historicSnapshot; set { _historicSnapshot = value; InvalidateVisual(); } }
    private IReadOnlyList<Observation>? _historicSnapshot;

    /// <summary>SteamIDs to ring as the spatial-targeting spotlight (players inside the selected area — Phase D).
    /// A set, so the per-player lookup in the render loop is O(1) (S-001: no per-frame allocation).</summary>
    public IReadOnlySet<string>? HighlightPlayerIds { get => _highlightPlayerIds; set { _highlightPlayerIds = value; InvalidateVisual(); } }
    private IReadOnlySet<string>? _highlightPlayerIds;
    private static readonly Pen SpotlightRing = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xD7, 0x3B)), 2.0));

    /// <summary>Player presence density grid (Phase E). Painted as a translucent wash under the markers; null = off.</summary>
    public HeatMapResult? Heat { get => _heat; set { _heat = value; InvalidateVisual(); } }
    private HeatMapResult? _heat;
    // Cool→hot density ramp, pre-frozen (S-001: no per-frame brush allocation). Alpha climbs with density so
    // faint cells don't bury the map. Index via HeatBucket.
    private static readonly Brush[] HeatRamp =
    {
        Frozen(new SolidColorBrush(Color.FromArgb(0x55, 0x2E, 0x6B, 0xE0))),  // sparse — blue
        Frozen(new SolidColorBrush(Color.FromArgb(0x66, 0x2E, 0xC8, 0xE0))),  // cyan
        Frozen(new SolidColorBrush(Color.FromArgb(0x7A, 0x4C, 0xFF, 0x7A))),  // green
        Frozen(new SolidColorBrush(Color.FromArgb(0x96, 0xF2, 0xD7, 0x4E))),  // yellow
        Frozen(new SolidColorBrush(Color.FromArgb(0xB4, 0xE8, 0x3A, 0x3A))),  // busiest — red
    };

    /// <summary>Line-of-sight overlay (Phase F): a sight line drawn observer→target, green while clear and red
    /// past the first obstruction. Null = the LOS tool is off. Endpoints carry a gold dot; a blocked line gets an X.</summary>
    public (Vec3 Observer, Vec3 Target, bool Visible, Vec3? Obstruction)? Los
    {
        get => _los;
        set { _los = value; InvalidateVisual(); }
    }
    private (Vec3 Observer, Vec3 Target, bool Visible, Vec3? Obstruction)? _los;
    private static readonly Pen LosClearPen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xE6, 0x4C, 0xFF, 0x7A)), 2.2));
    private static readonly Pen LosBlockedPen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xE6, 0xE8, 0x3A, 0x3A)), 2.2));
    private static readonly Brush LosEndFill = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xD7, 0x3B)));

    /// <summary>Viewshed overlay (Phase F): the area an observer can see, shaded as a fan of wedges from the observer
    /// out to the swept radius. Null = the viewshed tool is off or there's nothing to show.</summary>
    public ViewshedResult? Viewshed { get => _viewshed; set { _viewshed = value; InvalidateVisual(); } }
    private ViewshedResult? _viewshed;
    private static readonly Brush ViewshedFill = Frozen(new SolidColorBrush(Color.FromArgb(0x4A, 0x6F, 0xD9, 0x8A)));

    public bool ShowOnline { get => _showOnline; set { _showOnline = value; InvalidateVisual(); } }
    private bool _showOnline = true;
    /// <summary>Players not in the last list, at their last known position.</summary>
    public bool ShowPlayers { get => _showPlayers; set { _showPlayers = value; InvalidateVisual(); } }
    private bool _showPlayers;
    public bool ShowFlags { get => _showFlags; set { _showFlags = value; InvalidateVisual(); } }
    private bool _showFlags;
    /// <summary>Vehicles from the last #ListSpawnedVehicles output.</summary>
    public IReadOnlyList<VehicleRecord> Vehicles { get => _vehicles; set { _vehicles = value ?? Array.Empty<VehicleRecord>(); InvalidateVisual(); } }
    private IReadOnlyList<VehicleRecord> _vehicles = Array.Empty<VehicleRecord>();
    public bool ShowVehicles { get => _showVehicles; set { _showVehicles = value; InvalidateVisual(); } }
    public bool LabelVehicleIds { get => _labelVehicleIds; set { _labelVehicleIds = value; InvalidateVisual(); } }
    private bool _labelVehicleIds;
    private bool _showVehicles;

    /// <summary>The globally selected vehicle, drawn with a highlight; null = none.</summary>
    public VehicleRecord? SelectedVehicle { get => _selectedVehicle; set { _selectedVehicle = value; InvalidateVisual(); } }
    private VehicleRecord? _selectedVehicle;
    /// <summary>Raised when a vehicle icon is clicked (select it in the Vehicles bar).</summary>
    public event Action<VehicleRecord>? VehicleSelected;
    /// <summary>Player tracks, one list per unbroken run of positions.</summary>
    public IReadOnlyList<IReadOnlyList<TrackPoint>> Tracks { get => _tracks; set { _tracks = value ?? Array.Empty<IReadOnlyList<TrackPoint>>(); InvalidateVisual(); } }
    private IReadOnlyList<IReadOnlyList<TrackPoint>> _tracks = Array.Empty<IReadOnlyList<TrackPoint>>();
    public bool ShowTracks { get => _showTracks; set { _showTracks = value; InvalidateVisual(); } }
    private bool _showTracks;
    public bool ShowBookmarks { get => _showBookmarks; set { _showBookmarks = value; InvalidateVisual(); } }
    private bool _showBookmarks = true;

    /// <summary>The island's map overlays (threat zones, hunting areas); null when none are loaded.</summary>
    public MapFeatures? Features { get => _features; set { _features = value; InvalidateVisual(); } }
    private MapFeatures? _features;
    public bool ShowThreatZones { get => _showThreat; set { _showThreat = value; InvalidateVisual(); } }
    private bool _showThreat;
    public bool ShowHuntingAreas { get => _showHunting; set { _showHunting = value; InvalidateVisual(); } }
    private bool _showHunting;
    public bool ShowWater { get => _showWater; set { _showWater = value; InvalidateVisual(); } }
    private bool _showWater;
    /// <summary>The saltwater sea, drawn as its own overlay (separate from freshwater <see cref="ShowWater"/>).</summary>
    public bool ShowSea { get => _showSea; set { _showSea = value; InvalidateVisual(); } }
    private bool _showSea;
    public bool ShowPatrolPaths { get => _showPatrol; set { _showPatrol = value; InvalidateVisual(); } }
    private bool _showPatrol;
    public bool ShowLocations { get => _showLocations; set { _showLocations = value; InvalidateVisual(); } }
    private bool _showLocations;

    // Per-overlay opacity (0.05–1) for the area overlays, driven by the unified Overlays list. 1 = opaque; the
    // draw blocks wrap in PushOpacity when a value is < 1. Visibility still lives on the Show* flags above, so an
    // overlay at low opacity is still only drawn when its flag is on.
    public double TracksOpacity { get => _tracksOpacity; set { _tracksOpacity = value; InvalidateVisual(); } }
    private double _tracksOpacity = 1.0;
    public double ThreatOpacity { get => _threatOpacity; set { _threatOpacity = value; InvalidateVisual(); } }
    private double _threatOpacity = 1.0;
    public double HuntingOpacity { get => _huntingOpacity; set { _huntingOpacity = value; InvalidateVisual(); } }
    private double _huntingOpacity = 1.0;
    public double PatrolOpacity { get => _patrolOpacity; set { _patrolOpacity = value; InvalidateVisual(); } }
    private double _patrolOpacity = 1.0;
    public double LocationsOpacity { get => _locationsOpacity; set { _locationsOpacity = value; InvalidateVisual(); } }
    private double _locationsOpacity = 1.0;
    public double WaterOpacity { get => _waterOpacity; set { _waterOpacity = value; InvalidateVisual(); } }
    private double _waterOpacity = 1.0;
    public double SeaOpacity { get => _seaOpacity; set { _seaOpacity = value; InvalidateVisual(); } }
    private double _seaOpacity = 1.0;
    public double BookmarksOpacity { get => _bookmarksOpacity; set { _bookmarksOpacity = value; InvalidateVisual(); } }
    private double _bookmarksOpacity = 1.0;

    // The order the five area overlays draw in, bottom-first (so DrawFeatures iterates it forward: the first entry
    // is painted first / underneath, the last on top). The unified Overlays list persists the order top-first and
    // the VM reverses it into this field via SetAreaOverlayOrder, so the array below is also the built-in default.
    private enum AreaOverlay { Water, Threat, Hunting, Patrol, Locations, Sea }
    // The built-in default, bottom-first: the sea sits under freshwater, which sits under the zones and place names.
    private static readonly AreaOverlay[] DefaultAreaOrder =
        { AreaOverlay.Sea, AreaOverlay.Water, AreaOverlay.Threat, AreaOverlay.Hunting, AreaOverlay.Patrol, AreaOverlay.Locations };
    private readonly AreaOverlay[] _areaOrder = (AreaOverlay[])DefaultAreaOrder.Clone();

    /// <summary>Set the area overlays' draw order from overlay ids given <b>bottom-first</b> (the VM reverses the
    /// top-first list it shows). Unknown ids are ignored and any missing overlay keeps its default slot, so the
    /// renderer always has all five exactly once. Rewrites <see cref="_areaOrder"/> in place (no per-render
    /// allocation, S-001) and redraws only when the order actually changed.</summary>
    public void SetAreaOverlayOrder(IReadOnlyList<string> idsBottomFirst)
    {
        var changed = false;
        var filled = 0;
        var seen = 0;   // bit per overlay already placed (no per-call allocation)
        // First pass: lay down the ids we recognise, in the given order, each at most once.
        for (var i = 0; i < idsBottomFirst.Count && filled < _areaOrder.Length; i++)
        {
            if (!TryArea(idsBottomFirst[i], out var a)) continue;
            var bit = 1 << (int)a;
            if ((seen & bit) != 0) continue;
            seen |= bit;
            if (_areaOrder[filled] != a) { _areaOrder[filled] = a; changed = true; }
            filled++;
        }
        // Second pass: append any overlay the caller left out, in the built-in default order, so none is dropped.
        foreach (var a in DefaultAreaOrder)
        {
            if (filled >= _areaOrder.Length) break;
            if ((seen & (1 << (int)a)) != 0) continue;
            if (_areaOrder[filled] != a) { _areaOrder[filled] = a; changed = true; }
            filled++;
        }
        if (changed) InvalidateVisual();
    }

    private static bool TryArea(string id, out AreaOverlay a)
    {
        switch (id)
        {
            case "water": a = AreaOverlay.Water; return true;
            case "sea": a = AreaOverlay.Sea; return true;
            case "threat": a = AreaOverlay.Threat; return true;
            case "hunting": a = AreaOverlay.Hunting; return true;
            case "patrol": a = AreaOverlay.Patrol; return true;
            case "locations": a = AreaOverlay.Locations; return true;
            default: a = AreaOverlay.Water; return false;
        }
    }

    /// <summary>The loaded terrain height grid; the temperature overlay is computed from it.</summary>
    public GroundGrid? Terrain
    {
        get => _terrain;
        set { if (!ReferenceEquals(_terrain, value)) { _terrain = value; _tempBitmap = null; _seaBitmap = null; _seaHiBitmap = null; InvalidateVisual(); } }
    }
    private GroundGrid? _terrain;
    public bool ShowTemperature { get => _showTemp; set { _showTemp = value; InvalidateVisual(); } }
    private bool _showTemp;
    private WriteableBitmap? _tempBitmap;
    private double _tempMinC, _tempMaxC, _tempFarX, _tempFarY;

    // The saltwater sea, derived from the terrain grid: ground below sea level (world Z = 0). Covers the whole island
    // and the Z archipelago, which the single ocean-spline water body does not. Rasterised once, like the temperature overlay.
    private const double SeaLevelCm = 0;
    private WriteableBitmap? _seaBitmap;
    private WriteableBitmap? _seaHiBitmap;   // the same sea, tinted gold, for when a saltwater fish is selected
    private double _seaFarX, _seaFarY;
    private static readonly uint SeaPixel = (0x74u << 24) | (0x2Eu << 16) | (0x6Cu << 8) | 0xA6u; // saltwater #2E6CA6, ~45% alpha
    private static readonly uint SeaHiPixel = (0x66u << 24) | (0xFFu << 16) | (0xD7u << 8) | 0x00u; // selected saltwater highlight #FFD700, ~40% alpha

    public GridStyle GridStyle { get => _gridStyle; set { _gridStyle = value; InvalidateVisual(); } }

    private Vec3? _self;
    /// <summary>"You are here" marker (the last Ctrl+C position), drawn on top of everything; null hides it. Used by the minimap.</summary>
    public Vec3? SelfPosition { get => _self; set { _self = value; InvalidateVisual(); } }

    private bool _showRangeRings;
    /// <summary>Draw concentric range rings centered on <see cref="SelfPosition"/> (minimap only).</summary>
    public bool ShowRangeRings { get => _showRangeRings; set { _showRangeRings = value; InvalidateVisual(); } }
    private IReadOnlyList<double> _rangeRingRadiiCm = Array.Empty<double>();
    /// <summary>Ring radii in world units (cm), innermost first; labeled in meters. Center is <see cref="SelfPosition"/>.</summary>
    public IReadOnlyList<double> RangeRingRadiiCm { get => _rangeRingRadiiCm; set { _rangeRingRadiiCm = value ?? Array.Empty<double>(); InvalidateVisual(); } }

    /// <summary>The marker under the cursor; its toggle-category is labeled on hover when the marker isn't labeled itself.</summary>
    private MapMarker? _hoverMarker;

    private double _labelUpright;
    /// <summary>Degrees to counter-rotate text labels, so they stay upright when the whole view is rotated (minimap). 0 = none.</summary>
    public double LabelUprightAngle { get => _labelUpright; set { _labelUpright = value; InvalidateVisual(); } }

    /// <summary>
    /// Clockwise-from-up bearing (degrees) of the on-screen direction from <paramref name="a"/> to <paramref name="b"/>:
    /// 0 points up (north), 90 right (east). NaN when there is no projection or the two points coincide.
    /// Used by the minimap to rotate toward the direction of travel.
    /// </summary>
    public double MapBearing(Vec3 a, Vec3 b)
    {
        if (_projection == null) return double.NaN;
        var (ax, ay) = _projection.ToMap(a.X, a.Y);
        var (bx, by) = _projection.ToMap(b.X, b.Y);
        double dx = bx - ax, dy = by - ay;
        if (dx * dx + dy * dy < 1e-6) return double.NaN;
        return Math.Atan2(dx, -dy) * 180.0 / Math.PI;
    }
    private GridStyle _gridStyle = GridStyle.Sectors;
    private SectorGrid? _grid;

    private static readonly Pen SectorPen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xA0, 0, 0, 0)), 2));
    private static readonly Pen KeypadPen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0)), 1));
    private static readonly Brush GridText = Frozen(new SolidColorBrush(Color.FromArgb(0xF0, 0xFF, 0xFF, 0xFF)));
    private static readonly Brush GridHalo = Frozen(new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)));
    private static readonly Typeface GridFace = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    // Map-features overlays (threat zones, hunting areas): a translucent fill under a solid outline, colored by tier/biome.
    private static readonly (Pen Pen, Brush Fill) ThreatHigh = AreaStyle("#E53935");
    private static readonly (Pen Pen, Brush Fill) ThreatMedium = AreaStyle("#FFB300");
    private static readonly (Pen Pen, Brush Fill) ThreatLow = AreaStyle("#7CB342");
    private static readonly (Pen Pen, Brush Fill) ThreatNone = AreaStyle("#9E9E9E");
    private static readonly (Pen Pen, Brush Fill) HuntingGame = AreaStyle("#8D6E4A");
    private static readonly (Pen Pen, Brush Fill) HuntingDen = AreaStyle("#8E44AD");
    private static readonly Pen PatrolPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0x6D, 0x3A)), 2) { LineJoin = PenLineJoin.Round, DashStyle = DashStyles.Dash });
    private static readonly Brush PatrolDot = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x6D, 0x3A)));
    private static readonly Brush LocationFill = Frozen(new SolidColorBrush(Color.FromRgb(0xF2, 0xD7, 0x4E)));
    // Freshwater: lakes and valley-filled rivers filled from their mined outline.
    private static readonly (Pen Pen, Brush Fill) WaterFresh = AreaStyle("#3D9BE0");
    private static readonly Brush LakeFill = Frozen(new SolidColorBrush(Color.FromArgb(0x88, 0x3D, 0x9B, 0xE0)));
    // Rivers: normally a closed, valley-filled outline (mined with WaterBody.Filled) filled with this brush. The width
    // and min-pixel floor below are only for the fallback — an older map-features.json, or a river whose valley the
    // miner couldn't trace, which carries a centreline stroked at the river mesh's real world width instead.
    private static readonly Brush RiverBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x9A, 0x3D, 0x9B, 0xE0)));
    private const double RiverWidthCm = 730;       // fallback stroke width when a river carries no valley fill or width
    private const double RiverMinPixels = 3;       // keep a thin fallback river visible when the whole island is in view

    private static (Pen, Brush) AreaStyle(string hex)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        var pen = Frozen(new Pen(new SolidColorBrush(c), 1.6));
        var fill = Frozen(new SolidColorBrush(Color.FromArgb(0x22, c.R, c.G, c.B)));
        return (pen, fill);
    }

    /// <summary>World point and nearest marker under the mouse; raised on move, click and right-click.</summary>
    public event Action<Vec3?, MapMarker?>? Hover;
    public event Action<Vec3, MapMarker?>? Clicked;
    public event Action<Vec3, MapMarker?>? ContextRequested;

    public double Zoom => _zoom;
    public (double X, double Y) CenterWorld => _projection == null ? (0, 0) : (_projection.ToWorld(_cx, _cy).X, _projection.ToWorld(_cx, _cy).Y);

    public MapView()
    {
        ClipToBounds = true;
        Focusable = true;
        Cursor = Cursors.Hand;
    }

    public void SetMap(MapTemplate template, string tileTemplate)
    {
        var first = _template == null;
        _template = template;
        _projection = new MapProjection(template.Settings);
        _grid = new SectorGrid(_projection);
        _tileTemplate = tileTemplate;
        if (first) { _cx = _projection.MapWidth / 2; _cy = _projection.MapHeight / 2; }
        InvalidateVisual();
    }

    /// <summary>Center on a world position (e.g. a player or saved location).</summary>
    public void CenterOn(double worldX, double worldY, double? zoom = null)
    {
        if (_projection == null) return;
        (_cx, _cy) = _projection.ToMap(worldX, worldY);
        if (zoom is { } z) _zoom = Math.Clamp(z, 0, 8);
        InvalidateVisual();
    }

    /// <summary>Center on a world position, zoomed so this many world units around it fit the view.</summary>
    public void Frame(double worldX, double worldY, double worldRadius)
    {
        if (_projection == null) return;
        (_cx, _cy) = _projection.ToMap(worldX, worldY);
        var (edge, _) = _projection.ToMap(worldX + Math.Max(worldRadius, 1000), worldY);
        var units = Math.Abs(edge - _cx);
        var pixels = Math.Min(ActualWidth, ActualHeight) * 0.42;
        if (units > 0 && pixels > 0) _zoom = Math.Clamp(Math.Log2(pixels / units), 0, 8);
        InvalidateVisual();
    }

    private void Rebind<T>(ref IEnumerable<T>? field, IEnumerable<T>? value)
    {
        if (field is INotifyCollectionChanged oldC) oldC.CollectionChanged -= OnOverlayChanged;
        field = value;
        if (field is INotifyCollectionChanged newC) newC.CollectionChanged += OnOverlayChanged;
        InvalidateVisual();
    }

    private void OnOverlayChanged(object? sender, NotifyCollectionChangedEventArgs e) => InvalidateVisual();

    // ---------------------------------------------------------------- coordinates

    private double Scale => Math.Pow(2, _zoom);

    private Point ToScreen(double mx, double my) =>
        new((mx - _cx) * Scale + ActualWidth / 2, (my - _cy) * Scale + ActualHeight / 2);

    private (double X, double Y) ToMapUnits(Point p) =>
        (_cx + (p.X - ActualWidth / 2) / Scale, _cy + (p.Y - ActualHeight / 2) / Scale);

    // Phase E: paint the presence density grid as a translucent wash. Each world-cm cell projects to a map-unit
    // rect; cull anything off the visible window (left/top/right/bottom are the current view bounds in map units).
    // No per-frame allocation beyond the bounding Rects WPF needs (S-001: brushes come from the frozen ramp).
    private void DrawHeatMap(DrawingContext dc, double left, double top, double right, double bottom)
    {
        if (_heat is not { IsEmpty: false } heat || _projection == null) return;
        var cell = heat.CellCm;
        foreach (var c in heat.Cells)
        {
            var minX = c.MinX(cell);
            var minY = c.MinY(cell);
            var (mx0, my0) = _projection.ToMap(minX, minY);
            var (mx1, my1) = _projection.ToMap(minX + cell, minY + cell);
            double mnx = Math.Min(mx0, mx1), mxx = Math.Max(mx0, mx1);
            double mny = Math.Min(my0, my1), mxy = Math.Max(my0, my1);
            if (mxx < left || mnx > right || mxy < top || mny > bottom) continue;   // offscreen
            dc.DrawRectangle(HeatRamp[HeatBucket(heat.Intensity(c))], null, new Rect(ToScreen(mnx, mny), ToScreen(mxx, mxy)));
        }
    }

    private static int HeatBucket(double intensity)
    {
        var i = (int)(intensity * HeatRamp.Length);   // 0..1 → 0..len
        return i < 0 ? 0 : i >= HeatRamp.Length ? HeatRamp.Length - 1 : i;
    }

    // Phase F: draw the line-of-sight overlay on top of the markers. Clear in green; if blocked, green up to the
    // obstruction then red beyond it, with an X at the blocking ground point. Endpoints get a gold dot. Pens/brush
    // are pre-frozen (S-001). Projected through the same world→map→screen chain as every other marker.
    private void DrawLos(DrawingContext dc)
    {
        if (_los is not { } los || _projection == null) return;
        var (omx, omy) = _projection.ToMap(los.Observer.X, los.Observer.Y);
        var (tmx, tmy) = _projection.ToMap(los.Target.X, los.Target.Y);
        var o = ToScreen(omx, omy);
        var t = ToScreen(tmx, tmy);

        if (los.Visible)
        {
            dc.DrawLine(LosClearPen, o, t);
        }
        else if (los.Obstruction is { } obs)
        {
            var (bmx, bmy) = _projection.ToMap(obs.X, obs.Y);
            var b = ToScreen(bmx, bmy);
            dc.DrawLine(LosClearPen, o, b);     // clear up to the obstruction
            dc.DrawLine(LosBlockedPen, b, t);   // blocked beyond it
            dc.DrawLine(LosBlockedPen, new Point(b.X - 5, b.Y - 5), new Point(b.X + 5, b.Y + 5));
            dc.DrawLine(LosBlockedPen, new Point(b.X - 5, b.Y + 5), new Point(b.X + 5, b.Y - 5));
        }
        else
        {
            dc.DrawLine(LosBlockedPen, o, t);
        }

        dc.DrawEllipse(LosEndFill, MarkerOutline, o, 4, 4);
        dc.DrawEllipse(LosEndFill, MarkerOutline, t, 4, 4);
    }

    // Phase F: shade the viewshed as a fan of wedges from the observer. Each ray owns an angular slice (half the gap
    // on each side); its visible spans become filled quads out along that slice. One geometry, one frozen fill, no
    // per-render resource allocation (S-001) — geometry per frame matches the water/patrol polygons. Projected through
    // the same world→map→screen chain as every other overlay, so it tracks pan and zoom.
    private void DrawViewshed(DrawingContext dc)
    {
        if (_viewshed is not { IsEmpty: false } vs || _projection == null || vs.RayCount <= 0) return;
        var half = Math.PI / vs.RayCount;

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            foreach (var ray in vs.Rays)
            {
                if (ray.Spans.Count == 0) continue;
                double cosLo = Math.Cos(ray.Bearing - half), sinLo = Math.Sin(ray.Bearing - half);
                double cosHi = Math.Cos(ray.Bearing + half), sinHi = Math.Sin(ray.Bearing + half);
                foreach (var s in ray.Spans)
                {
                    ctx.BeginFigure(WedgePoint(vs.ObserverX, vs.ObserverY, cosLo, sinLo, s.FromCm), true, true);
                    ctx.LineTo(WedgePoint(vs.ObserverX, vs.ObserverY, cosLo, sinLo, s.ToCm), false, false);
                    ctx.LineTo(WedgePoint(vs.ObserverX, vs.ObserverY, cosHi, sinHi, s.ToCm), false, false);
                    ctx.LineTo(WedgePoint(vs.ObserverX, vs.ObserverY, cosHi, sinHi, s.FromCm), false, false);
                }
            }
        }
        geo.Freeze();
        dc.DrawGeometry(ViewshedFill, null, geo);
    }

    private Point WedgePoint(double ox, double oy, double cos, double sin, double distCm)
    {
        var (mx, my) = _projection!.ToMap(ox + cos * distCm, oy + sin * distCm);
        return ToScreen(mx, my);
    }

    // ---------------------------------------------------------------- drawing

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Background, null, new Rect(RenderSize));
        if (_template == null || _projection == null || _tileTemplate == null || Data == null) return;

        var s = _template.Settings;
        var scale = Scale;
        // Use the native tile level at or just above the view zoom so tiles are never upscaled much.
        var nz = Math.Clamp((int)Math.Ceiling(_zoom), s.MinNativeZoom, s.MaxNativeZoom);
        var tileUnits = s.TileSize / Math.Pow(2, nz);
        var tilesX = (int)Math.Ceiling(_projection.MapWidth / tileUnits);
        var tilesY = (int)Math.Ceiling(_projection.MapHeight / tileUnits);

        var (left, top) = ToMapUnits(new Point(0, 0));
        var (right, bottom) = ToMapUnits(new Point(ActualWidth, ActualHeight));
        var x0 = Math.Max(0, (int)Math.Floor(left / tileUnits)); var x1 = Math.Min(tilesX - 1, (int)Math.Floor(right / tileUnits));
        var y0 = Math.Max(0, (int)Math.Floor(top / tileUnits)); var y1 = Math.Min(tilesY - 1, (int)Math.Floor(bottom / tileUnits));

        // The base-map stack, bottom-first. With no stack set (minimap/mission), fall back to the single tile
        // template plus the temperature overlay on top, matching the old single-layer behavior.
        var layers = _baseLayers;
        if (layers.Count == 0)
        {
            var fb = new List<MapRenderLayer> { new(_tileTemplate, false, 1.0) };
            if (_showTemp) fb.Add(new MapRenderLayer(null, true, 1.0));
            layers = fb;
        }

        // Only the lowest tile layer paints placeholders, so upper transparent layers never flash gray boxes
        // over tiles that are already drawn underneath.
        var bottomTileIndex = -1;
        for (var i = 0; i < layers.Count; i++) if (!layers[i].Temperature) { bottomTileIndex = i; break; }
        var anyTemperature = false;

        for (var i = 0; i < layers.Count; i++)
        {
            var layer = layers[i];
            var opacity = Math.Clamp(layer.Opacity, 0, 1);
            if (opacity <= 0) continue;
            var pushed = opacity < 1.0;
            if (pushed) dc.PushOpacity(opacity);
            if (layer.Temperature) { DrawTemperatureCore(dc); anyTemperature = true; }
            else if (layer.TileUrl != null) DrawTileLayer(dc, layer.TileUrl, nz, tileUnits, scale, x0, x1, y0, y1, i == bottomTileIndex);
            if (pushed) dc.Pop();
        }

        DrawHeatMap(dc, left, top, right, bottom);
        DrawViewshed(dc);
        DrawGrid(dc);
        DrawFeatures(dc);
        DrawFishing(dc);

        // Markers: small enough not to bury the map when zoomed out.
        var r = Math.Clamp(2 + _zoom * 1.2, 3, 9);
        foreach (var m in _markers)
        {
            if (m.MapX < left - 1 || m.MapX > right + 1 || m.MapY < top - 1 || m.MapY > bottom + 1) continue;
            var p = ToScreen(m.MapX, m.MapY);
            Categories.TryGetValue(m.CategoryId, out var cat);
            dc.DrawEllipse(BrushFor(cat?.Background ?? "#888888"), MarkerOutline, p, r, r);
            // Markers with no title of their own (e.g. fishing spots) fall back to the category name.
            if (_zoom >= 5.5) Label(dc, string.IsNullOrWhiteSpace(m.Title) ? cat?.Name ?? "" : m.Title, p, r);
        }

        if (_showBookmarks && _bookmarks != null)
        {
            var bookmarksPushed = _bookmarksOpacity < 1.0;
            if (bookmarksPushed) dc.PushOpacity(_bookmarksOpacity);
            foreach (var b in _bookmarks)
            {
                var (mx, my) = _projection.ToMap(b.X, b.Y);
                var p = ToScreen(mx, my);
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    ctx.BeginFigure(new Point(p.X, p.Y - 8), true, true);
                    ctx.PolyLineTo(new[] { new Point(p.X + 6, p.Y), new Point(p.X, p.Y + 8), new Point(p.X - 6, p.Y) }, true, true);
                }
                g.Freeze();
                // A per-bookmark colour turns a saved location into an annotation marker; BrushFor caches the brush
                // (no per-render allocation, S-001). Blank keeps the default orange pin.
                var fill = string.IsNullOrWhiteSpace(b.Color) ? BookmarkFill : BrushFor(b.Color);
                dc.DrawGeometry(fill, MarkerOutline, g);
                Label(dc, b.Name, p, 8);
            }
            if (bookmarksPushed) dc.Pop();
        }

        if (_showAnnotations) DrawAnnotations(dc);

        if (_showFlags && _flags != null && !_historicMode)
            foreach (var f in _flags)
            {
                var (mx, my) = _projection.ToMap(f.Location.X, f.Location.Y);
                var p = ToScreen(mx, my);
                // A pole with a pennant; the pole's foot is the flag's position.
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    ctx.BeginFigure(new Point(p.X, p.Y - 14), true, true);
                    ctx.PolyLineTo(new[] { new Point(p.X + 10, p.Y - 10), new Point(p.X, p.Y - 6) }, true, true);
                }
                g.Freeze();
                dc.DrawLine(FlagPole, new Point(p.X, p.Y), new Point(p.X, p.Y - 14));
                dc.DrawGeometry(FlagFill, MarkerOutline, g);
                if (_zoom >= 3) Label(dc, f.Label, p, 6);
            }

        if (_showVehicles && !_historicMode)
            foreach (var v in _vehicles)
            {
                var (mx, my) = _projection.ToMap(v.Location.X, v.Location.Y);
                var p = ToScreen(mx, my);
                dc.DrawRoundedRectangle(VehicleFill, MarkerOutline, new Rect(p.X - 6, p.Y - 4, 12, 8), 2, 2);
                if (_selectedVehicle != null && (ReferenceEquals(v, _selectedVehicle)
                        || (v.Id.Length > 0 && v.Id == _selectedVehicle.Id)))
                    dc.DrawRoundedRectangle(null, SelectedRing, new Rect(p.X - 9, p.Y - 7, 18, 14), 3, 3);
                var name = v.Code.StartsWith("BPC_", StringComparison.OrdinalIgnoreCase) ? v.Code[4..] : v.Code;
                // While filtering by car ID, the few cars left are labeled with their ID at any zoom.
                if (_labelVehicleIds)
                {
                    var owner = v.OwnerSteamId.Length == 0 ? null
                        : _players?.FirstOrDefault(pl => pl.SteamId == v.OwnerSteamId) is { } o && o.Nickname.Length > 0 ? o.Nickname : v.OwnerSteamId;
                    Label(dc, (v.Id.Length > 0 ? $"{name} #{v.Id}" : name) + (owner != null ? $" ({owner})" : ""), p, 6);
                }
                else if (_zoom >= 3) Label(dc, name, p, 6);
            }

        if (_showTracks)
        {
            var tracksPushed = _tracksOpacity < 1.0;
            if (tracksPushed) dc.PushOpacity(_tracksOpacity);
            DrawTracks(dc);
            if (tracksPushed) dc.Pop();
        }
        DrawMission(dc);

        if ((_showPlayers || _showOnline) && _players != null && !_historicMode)
        {
            var nowAge = DateTime.Now;   // one clock read per frame; LastSeen is local time (S-001: no alloc)
            foreach (var pl in _players)
            {
                if (pl.Location is not { } loc) continue;
                var online = _listedAt is { } at && pl.LastSeen >= at;
                if (online ? !_showOnline : !_showPlayers) continue;
                var (mx, my) = _projection.ToMap(loc.X, loc.Y);
                var p = ToScreen(mx, my);
                var op = _markerAgeFade is { } fade ? fade.OpacityAt(pl.LastSeen, nowAge) : 1.0;
                var pushed = op < 1.0;
                if (pushed) dc.PushOpacity(op);
                dc.DrawEllipse(online ? PlayerFill : OfflineFill, MarkerOutline, p, 6, 6);
                if (_highlightPlayerIds != null && pl.SteamId.Length > 0 && _highlightPlayerIds.Contains(pl.SteamId))
                    dc.DrawEllipse(null, SpotlightRing, p, 11, 11);
                if (_selectedPlayer != null && pl.SteamId == _selectedPlayer.SteamId) dc.DrawEllipse(null, SelectedRing, p, 9, 9);
                Label(dc, string.IsNullOrWhiteSpace(pl.Nickname) ? pl.SteamId : pl.Nickname, p, 6);
                if (pushed) dc.Pop();
            }
        }

        if (!_historicMode) DrawSharedPlayers(dc);
        if (_historicMode) DrawHistoricSnapshot(dc);

        if (anyTemperature && _terrain != null) DrawTemperatureLegend(dc);
        if (_showRangeRings) DrawRangeRings(dc);
        DrawSelf(dc);
        DrawLos(dc);
        DrawHoverLabel(dc);
        if (ShapeActive) DrawShapeEditing(dc);
    }

    /// <summary>
    /// Draw the historic snapshot — one marker per entity as it was last known as of <see cref="HistoricAsOf"/> —
    /// in place of the live markers during time-slider replay. Each marker is dimmed by its age relative to the
    /// as-of time (reusing the C1 <see cref="MarkerAgeFade"/>), so a position recorded long before the scrub point
    /// reads as faint. Players/vehicles/flags still obey their own visibility toggles. View-only: no hit-testing.
    /// </summary>
    private void DrawHistoricSnapshot(DrawingContext dc)
    {
        if (_projection == null || _historicSnapshot is not { Count: > 0 } snap) return;
        var asOf = _historicAsOf;
        foreach (var o in snap)
        {
            if (o.Position is not { } loc) continue;
            if (o.Kind == EntityKind.Player && !_showOnline && !_showPlayers) continue;
            if (o.Kind == EntityKind.Vehicle && !_showVehicles) continue;
            if (o.Kind == EntityKind.Flag && !_showFlags) continue;
            var (mx, my) = _projection.ToMap(loc.X, loc.Y);
            var p = ToScreen(mx, my);
            if (Offscreen(p, 16)) continue;
            var op = _markerAgeFade is { } fade ? fade.OpacityFor(asOf - o.Time) : 1.0;
            var pushed = op < 1.0;
            if (pushed) dc.PushOpacity(op);
            switch (o.Kind)
            {
                case EntityKind.Vehicle:
                    dc.DrawRoundedRectangle(VehicleFill, MarkerOutline, new Rect(p.X - 6, p.Y - 4, 12, 8), 2, 2);
                    break;
                case EntityKind.Flag:
                    dc.DrawEllipse(FlagFill, MarkerOutline, p, 5, 5);
                    break;
                case EntityKind.SharedPing:
                    dc.DrawEllipse(FriendFill, FriendPen, p, 6, 6);
                    break;
                default:   // Player (and any Marker) as a round dot
                    dc.DrawEllipse(PlayerFill, MarkerOutline, p, 6, 6);
                    break;
            }
            if (_zoom >= 3 && !string.IsNullOrWhiteSpace(o.Name)) Label(dc, o.Name!, p, 6);
            if (pushed) dc.Pop();
        }
    }

    /// <summary>Label the hovered marker with its toggle-category, so the anonymous dots say what they are when the
    /// marker's own title isn't being drawn (it only draws once zoomed well in).</summary>
    private void DrawHoverLabel(DrawingContext dc)
    {
        if (_hoverMarker is not { } m || _zoom >= 5.5) return; // its own title already shows when zoomed in
        var p = ToScreen(m.MapX, m.MapY);
        Categories.TryGetValue(m.CategoryId, out var cat);
        var text = !string.IsNullOrWhiteSpace(cat?.Name) ? cat!.Name : m.Title;
        var r = Math.Clamp(2 + _zoom * 1.2, 3, 9);
        Label(dc, text, p, r);
    }

    /// <summary>Concentric range rings centered on the player, each labeled with its distance in meters. Under the self marker.</summary>
    private void DrawRangeRings(DrawingContext dc)
    {
        if (_projection == null || _self is not { } loc || _rangeRingRadiiCm.Count == 0) return;
        var c = WorldToScreen(loc);
        var n = _rangeRingRadiiCm.Count;
        for (var i = 0; i < n; i++)
        {
            var cm = _rangeRingRadiiCm[i];
            var r = WorldToPixels(loc, cm);
            if (r < 2) continue;                              // too small to read at this zoom
            if (c.X + r < 0 || c.X - r > ActualWidth || c.Y + r < 0 || c.Y - r > ActualHeight) continue; // fully off-screen
            // Green (closest) to red (furthest): map this ring's position to the prebuilt gradient.
            var pen = RangeRingPens[n <= 1 ? 0 : (int)Math.Round((double)i / (n - 1) * (RangeRingPens.Length - 1))];
            dc.DrawEllipse(null, pen, c, r, r);
            // Label the distance (meters) at the top of the ring once it's big enough not to pile up at the center.
            if (r >= 22) Label(dc, $"{cm / 100:0.#} m", new Point(c.X, c.Y - r), 2);
        }
    }

    // A smooth green -> amber -> red ramp of frozen pens for the range rings (built once; see RangeRingPens).
    private static Pen[] BuildRangeRingPens()
    {
        const int steps = 32;
        var pens = new Pen[steps];
        for (var i = 0; i < steps; i++)
        {
            var t = (double)i / (steps - 1);
            var pen = new Pen(new SolidColorBrush(RangeRingColor(t)), 1.3);
            pen.Freeze();
            pens[i] = pen;
        }
        return pens;
    }

    /// <summary>Range-ring colour at fraction <paramref name="t"/> (0 = closest/green, 1 = furthest/red), via amber.</summary>
    private static Color RangeRingColor(double t)
    {
        // Two-stop lerp: green (0) -> amber (0.5) -> red (1), at a steady alpha.
        (int R, int G, int B) lo, hi;
        double u;
        if (t < 0.5) { lo = (0x3C, 0xE0, 0x50); hi = (0xF0, 0xD0, 0x30); u = t / 0.5; }
        else { lo = (0xF0, 0xD0, 0x30); hi = (0xE0, 0x3C, 0x3C); u = (t - 0.5) / 0.5; }
        byte L(int a, int b) => (byte)Math.Round(a + (b - a) * u);
        return Color.FromArgb(0xD0, L(lo.R, hi.R), L(lo.G, hi.G), L(lo.B, hi.B));
    }

    /// <summary>The "you are here" crosshair + dot, on top of everything.</summary>
    private void DrawSelf(DrawingContext dc)
    {
        if (_projection == null || _self is not { } loc) return;
        var p = WorldToScreen(loc);
        dc.DrawLine(SelfCross, new Point(p.X - 10, p.Y), new Point(p.X + 10, p.Y));
        dc.DrawLine(SelfCross, new Point(p.X, p.Y - 10), new Point(p.X, p.Y + 10));
        dc.DrawEllipse(SelfFill, SelfOutline, p, 5, 5);
    }

    // Saturated enough to read on the map's greens and grays; a player keeps their color.
    private static readonly Pen[] TrackPens = new[] { "#FF4D4D", "#FFB300", "#00E5FF", "#FF40FF", "#7CFF4D", "#FFFFFF", "#4D7CFF", "#FF8A65" }
        .Select(c => { var pen = new Pen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)), 2.5) { LineJoin = PenLineJoin.Round }; pen.Freeze(); return pen; }).ToArray();

    /// <summary>A line for each run: hollow ring and time where it starts, solid dot and time where it ends.</summary>
    private void DrawTracks(DrawingContext dc)
    {
        if (_projection == null) return;
        foreach (var run in _tracks)
        {
            var hash = 0;
            foreach (var c in run[0].SteamId) hash = unchecked(hash * 31 + c);
            var pen = TrackPens[(hash & int.MaxValue) % TrackPens.Length];

            var points = new List<Point>(run.Count);
            foreach (var t in run)
            {
                var (mx, my) = _projection.ToMap(t.Location.X, t.Location.Y);
                var p = ToScreen(mx, my);
                // Points closer than a couple of pixels add nothing but work.
                if (points.Count == 0 || (p - points[^1]).LengthSquared >= 4) points.Add(p);
            }
            if (points.Count > 1)
            {
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    ctx.BeginFigure(points[0], false, false);
                    ctx.PolyLineTo(points.Skip(1).ToList(), true, true);
                }
                g.Freeze();
                dc.DrawGeometry(null, pen, g);
            }
            dc.DrawEllipse(Brushes.Black, pen, points[0], 4, 4);
            dc.DrawEllipse(pen.Brush, MarkerOutline, points[^1], 4, 4);
            if (_zoom < 3) continue;
            var who = string.IsNullOrWhiteSpace(run[0].Name) ? run[0].SteamId : run[0].Name;
            Label(dc, $"{who} {TrackTime(run[0].At)}", points[0], 5);
            if (run.Count > 1) Label(dc, TrackTime(run[^1].At), points[^1], 5);
        }
    }

    private static string TrackTime(DateTimeOffset at) =>
        at.LocalDateTime.ToString(at.LocalDateTime.Date == DateTime.Today ? "HH:mm" : "MMM d HH:mm", CultureInfo.CurrentCulture);

    // ---------------------------------------------------------------- the mission overlay

    /// <summary>The mission tab's plan, drawn over the map.</summary>
    public Mission? Mission { get => _mission; set { _mission = value; InvalidateVisual(); } }
    private Mission? _mission;
    public MissionPhase? SelectedPhase { get => _selPhase; set { _selPhase = value; InvalidateVisual(); } }
    private MissionPhase? _selPhase;
    public MissionSpawn? SelectedSpawn { get => _selSpawn; set { _selSpawn = value; InvalidateVisual(); } }
    private MissionSpawn? _selSpawn;

    private static readonly Pen RoutePen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xD0, 0xFF, 0xFF, 0xFF)), 2) { DashStyle = DashStyles.Dash });
    private static readonly Pen PhaseRing = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x1E)), 2));
    private static readonly Brush PhaseArea = Frozen(new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0x8A, 0x1E)));
    private static readonly Brush PhaseBadge = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x1E)));
    private static readonly Brush PhaseBadgeDim = Frozen(new SolidColorBrush(Color.FromRgb(0x5A, 0x64, 0x6A)));
    private static readonly Pen TriggerRing = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xD5, 0x4D)), 1.5) { DashStyle = DashStyles.Dash });
    private static readonly Pen HoldRing = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0x4D, 0x4D)), 1.5) { DashStyle = DashStyles.Dot });
    private static readonly Pen SelectedPin = Frozen(new Pen(Brushes.White, 2.5));
    private static readonly Brush PinPending = Frozen(new SolidColorBrush(Color.FromRgb(0xE8, 0xEC, 0xEE)));
    private static readonly Brush PinSpawned = Frozen(new SolidColorBrush(Color.FromRgb(0x4C, 0xD9, 0x64)));
    private static readonly Brush PinPartial = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xB3, 0x00)));
    private static readonly Brush PinRefused = Frozen(new SolidColorBrush(Color.FromRgb(0xE5, 0x39, 0x35)));
    private static readonly Brush PinSent = Frozen(new SolidColorBrush(Color.FromRgb(0x4D, 0xA6, 0xFF)));

    private double WorldToPixels(Vec3 at, double worldUnits)
    {
        var (x0, _) = _projection!.ToMap(at.X, at.Y);
        var (x1, _) = _projection.ToMap(at.X + worldUnits, at.Y);
        return Math.Abs(x1 - x0) * Scale;
    }

    private Point WorldToScreen(Vec3 at)
    {
        var (mx, my) = _projection!.ToMap(at.X, at.Y);
        return ToScreen(mx, my);
    }

    /// <summary>On-screen distance between two world spots, for clicking pins at any zoom.</summary>
    public double PixelDistance(Vec3 a, Vec3 b) => _projection == null ? double.MaxValue : (WorldToScreen(a) - WorldToScreen(b)).Length;

    private void DrawMission(DrawingContext dc)
    {
        if (_mission == null || _projection == null) return;

        // The route first, so everything else sits on it.
        var centres = _mission.Phases.Where(p => p.Center != null).Select(p => WorldToScreen(p.Center!.Value)).ToList();
        for (var i = 1; i < centres.Count; i++) dc.DrawLine(RoutePen, centres[i - 1], centres[i]);

        if (_selPhase?.Center is { } sc)
        {
            var r = WorldToPixels(sc, _selPhase.RadiusM * 100);
            dc.DrawEllipse(PhaseArea, PhaseRing, WorldToScreen(sc), r, r);
        }

        if (_selPhase != null)
            foreach (var s in _selPhase.Spawns)
            {
                var p = WorldToScreen(s.At);
                if (s.TriggerRadiusM > 0) { var r = WorldToPixels(s.At, s.TriggerRadiusM * 100); dc.DrawEllipse(null, TriggerRing, p, r, r); }
                if (s.HoldRadiusM > 0) { var r = WorldToPixels(s.At, s.HoldRadiusM * 100); dc.DrawEllipse(null, HoldRing, p, r, r); }
            }

        for (var i = 0; i < _mission.Phases.Count; i++)
        {
            var phase = _mission.Phases[i];
            if (phase.Center is not { } c) continue;
            var selected = phase == _selPhase;
            var p = WorldToScreen(c);
            var size = selected ? 12 : 9;
            dc.DrawEllipse(selected ? PhaseBadge : PhaseBadgeDim, SelectedPin, p, size, size);
            var number = new FormattedText((i + 1).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                GridFace, selected ? 14 : 11, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(number, new Point(p.X - number.Width / 2, p.Y - number.Height / 2));
            if (selected || _zoom >= 3) Label(dc, phase.Name, p, size);
        }

        if (_selPhase != null)
            foreach (var s in _selPhase.Spawns)
            {
                var p = WorldToScreen(s.At);
                var fill = s.State switch
                {
                    MissionSpawnState.Spawned => PinSpawned,
                    MissionSpawnState.Partial => PinPartial,
                    MissionSpawnState.Refused => PinRefused,
                    MissionSpawnState.Sent => PinSent,
                    _ => PinPending,
                };
                // Shape says what it is (vehicle, item or kit, creature), color says what happened to it.
                var selected = s == _selSpawn;
                var pen = selected ? SelectedPin : MarkerOutline;
                if (s.Kind == "vehicle") dc.DrawRoundedRectangle(fill, pen, new Rect(p.X - 8, p.Y - 5, 16, 10), 2, 2);
                else if (s.Kind is "item" or "kit") dc.DrawRectangle(fill, pen, new Rect(p.X - 5, p.Y - 5, 10, 10));
                else dc.DrawEllipse(fill, pen, p, selected ? 7 : 5, selected ? 7 : 5);
                if (selected || _zoom >= 5) Label(dc, s.Summary, p, 8);
            }
    }

    // ---------------------------------------------------------------- temperature heatmap (from the terrain grid)

    // A cold-to-warm ramp (blue → green → yellow → red); the overlay is half-transparent so the map reads through it.
    private static readonly (double P, byte R, byte G, byte B)[] TempStops =
    {
        (0.00, 0x31, 0x6A, 0xBF), (0.25, 0x5A, 0xB4, 0xD6), (0.50, 0x9E, 0xD9, 0x8A),
        (0.70, 0xFF, 0xE6, 0x59), (0.85, 0xF2, 0x8E, 0x2E), (1.00, 0xD7, 0x3A, 0x2C),
    };
    private const byte TempAlpha = 0x96;

    private static uint TempColor(double n)
    {
        for (var k = 1; k < TempStops.Length; k++)
        {
            if (n <= TempStops[k].P)
            {
                var (p0, r0, g0, b0) = TempStops[k - 1];
                var (p1, r1, g1, b1) = TempStops[k];
                var f = (n - p0) / (p1 - p0);
                byte L(byte a, byte b) => (byte)(a + ((b - a) * f));
                return ((uint)TempAlpha << 24) | ((uint)L(r0, r1) << 16) | ((uint)L(g0, g1) << 8) | L(b0, b1);
            }
        }

        var last = TempStops[^1];
        return ((uint)TempAlpha << 24) | ((uint)last.R << 16) | ((uint)last.G << 8) | last.B;
    }

    private WriteableBitmap BuildTemperatureBitmap(GroundGrid grid)
    {
        // Downsample so the bitmap is at most ~1000 px wide; temperature is smooth, so this is plenty and the GPU scales it.
        var step = Math.Max(1, (int)Math.Ceiling(grid.Width / 1000.0));
        var w = (grid.Width + step - 1) / step;
        var h = (grid.Height + step - 1) / step;
        _tempMaxC = Temperature.CelsiusAt(grid.MinHeightCm); // warmest: the lowest land
        _tempMinC = Temperature.CelsiusAt(grid.MaxHeightCm); // coldest: the highest peak
        _tempFarX = grid.OriginXCm + (w * step * (double)grid.CellSizeCm);
        _tempFarY = grid.OriginYCm + (h * step * (double)grid.CellSizeCm);
        var span = _tempMaxC - _tempMinC;
        var pixels = new uint[w * h];
        for (var j = 0; j < h; j++)
        {
            for (var i = 0; i < w; i++)
            {
                if (grid.HeightAtCell(i * step, j * step) is not { } cm)
                {
                    continue; // sea / hole: transparent (0)
                }

                var n = span > 0 ? Math.Clamp((Temperature.CelsiusAt(cm) - _tempMinC) / span, 0, 1) : 0.5;
                pixels[(j * w) + i] = TempColor(n);
            }
        }

        var bmp = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
        bmp.WritePixels(new Int32Rect(0, 0, w, h), pixels, w * 4, 0);
        bmp.Freeze();
        return bmp;
    }

    private WriteableBitmap BuildSeaBitmap(GroundGrid grid, uint pixel)
    {
        var step = Math.Max(1, (int)Math.Ceiling(grid.Width / 1400.0));
        var w = (grid.Width + step - 1) / step;
        var h = (grid.Height + step - 1) / step;
        _seaFarX = grid.OriginXCm + (w * step * (double)grid.CellSizeCm);
        _seaFarY = grid.OriginYCm + (h * step * (double)grid.CellSizeCm);
        var pixels = new uint[w * h];
        for (var j = 0; j < h; j++)
        {
            for (var i = 0; i < w; i++)
            {
                // Below sea level = saltwater; land and no-terrain stay transparent.
                if (grid.HeightAtCell(i * step, j * step) is { } cm && cm < SeaLevelCm)
                {
                    pixels[(j * w) + i] = pixel;
                }
            }
        }

        var bmp = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
        bmp.WritePixels(new Int32Rect(0, 0, w, h), pixels, w * 4, 0);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>The saltwater sea (terrain below sea level) as a flat translucent fill, under the spline water and markers.</summary>
    private void DrawSeaCore(DrawingContext dc)
    {
        if (_terrain is not { } grid || _projection == null) return;
        DrawSeaBitmap(dc, _seaBitmap ??= BuildSeaBitmap(grid, SeaPixel), grid);
    }

    /// <summary>Gold-tinted sea, drawn over the normal sea when a saltwater species is selected on the Fishing map.</summary>
    private void DrawSeaHighlight(DrawingContext dc)
    {
        if (_terrain is not { } grid || _projection == null) return;
        DrawSeaBitmap(dc, _seaHiBitmap ??= BuildSeaBitmap(grid, SeaHiPixel), grid);
    }

    /// <summary>Paints a sea bitmap at the terrain grid's world extent (the grid is an axis-aligned world rectangle).</summary>
    private void DrawSeaBitmap(DrawingContext dc, WriteableBitmap bmp, GroundGrid grid)
    {
        var s0 = WorldToScreen(new Vec3(grid.OriginXCm, grid.OriginYCm, 0));
        var s1 = WorldToScreen(new Vec3(_seaFarX, _seaFarY, 0));
        var a = (s1.X - s0.X) / bmp.PixelWidth;
        var c = (s1.Y - s0.Y) / bmp.PixelHeight;
        dc.PushTransform(new MatrixTransform(a, 0, 0, c, s0.X, s0.Y));
        dc.DrawImage(bmp, new Rect(0, 0, bmp.PixelWidth, bmp.PixelHeight));
        dc.Pop();
    }

    /// <summary>The altitude-based temperature overlay, a half-transparent heatmap under the grid and markers.
    /// Caller sets any layer opacity (via PushOpacity); this just paints the heatmap at its own per-pixel alpha.</summary>
    private void DrawTemperatureCore(DrawingContext dc)
    {
        if (_terrain is not { } grid || _projection == null) return;

        var bmp = _tempBitmap ??= BuildTemperatureBitmap(grid);
        // The projection is an axis-aligned affine map, so the grid's world extent is a transformed rectangle on screen.
        var s0 = WorldToScreen(new Vec3(grid.OriginXCm, grid.OriginYCm, 0));
        var s1 = WorldToScreen(new Vec3(_tempFarX, _tempFarY, 0));
        var a = (s1.X - s0.X) / bmp.PixelWidth;
        var c = (s1.Y - s0.Y) / bmp.PixelHeight;
        dc.PushTransform(new MatrixTransform(a, 0, 0, c, s0.X, s0.Y));
        dc.DrawImage(bmp, new Rect(0, 0, bmp.PixelWidth, bmp.PixelHeight));
        dc.Pop();
    }

    /// <summary>Draw one tile layer over the visible area. Only the lowest layer paints gray placeholders for
    /// tiles still loading; higher layers just leave gaps (showing the layers beneath) until their tiles arrive.</summary>
    private void DrawTileLayer(DrawingContext dc, string template, int nz, double tileUnits, double scale,
                               int x0, int x1, int y0, int y1, bool drawPlaceholders)
    {
        if (Data == null) return;
        for (var ty = y0; ty <= y1; ty++)
        for (var tx = x0; tx <= x1; tx++)
        {
            var origin = ToScreen(tx * tileUnits, ty * tileUnits);
            var rect = new Rect(origin.X, origin.Y, tileUnits * scale + 0.5, tileUnits * scale + 0.5);
            var task = Data.GetTileAsync(template, nz, tx, ty);
            if (task.IsCompletedSuccessfully && task.Result != null) dc.DrawImage(task.Result, rect);
            else
            {
                if (drawPlaceholders) dc.DrawRectangle(PlaceholderFill, null, rect);
                if (!task.IsCompleted) task.ContinueWith(_ => InvalidateVisual(), TaskScheduler.FromCurrentSynchronizationContext());
            }
        }
    }

    private static readonly Brush LegendBack = Frozen(new SolidColorBrush(Color.FromArgb(0xC0, 0x18, 0x1F, 0x24)));

    private void DrawTemperatureLegend(DrawingContext dc)
    {
        const double w = 150, barH = 10, pad = 8;
        var x = pad;
        var y = ActualHeight - pad - barH - 20;
        dc.DrawRoundedRectangle(LegendBack, null, new Rect(x - 4, y - 16, w + 8, barH + 34), 4, 4);
        var stops = new GradientStopCollection();
        foreach (var (p, r, g, b) in TempStops) stops.Add(new GradientStop(Color.FromRgb(r, g, b), p));
        var brush = new LinearGradientBrush(stops, new Point(0, 0), new Point(1, 0));
        dc.DrawText(new FormattedText("Avg temperature (est.)", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFace, 10.5, GridText,
            VisualTreeHelper.GetDpi(this).PixelsPerDip), new Point(x, y - 15));
        dc.DrawRectangle(brush, MarkerOutline, new Rect(x, y, w, barH));
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        dc.DrawText(new FormattedText(FormattableString.Invariant($"{_tempMinC:0}°C"), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFace, 10, GridText, dpi), new Point(x, y + barH + 1));
        var warm = new FormattedText(FormattableString.Invariant($"{_tempMaxC:0}°C"), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFace, 10, GridText, dpi);
        dc.DrawText(warm, new Point(x + w - warm.Width, y + barH + 1));
    }

    // ---------------------------------------------------------------- map-features overlays

    /// <summary>The island's threat zones (ellipses) and hunting areas (circles), drawn under the markers.</summary>
    private void DrawFeatures(DrawingContext dc)
    {
        if (_projection == null || _features == null) return;
        // Draw the area overlays in the user's order, bottom-first (the first entry is painted underneath). Each
        // method carries its own Show* gate and opacity push, so the loop just dispatches; iterating the fixed-size
        // field array allocates nothing per render (S-001).
        foreach (var overlay in _areaOrder)
        {
            switch (overlay)
            {
                case AreaOverlay.Water: DrawWaterOverlay(dc); break;
                case AreaOverlay.Sea: DrawSeaOverlay(dc); break;
                case AreaOverlay.Threat: DrawThreatOverlay(dc); break;
                case AreaOverlay.Hunting: DrawHuntingOverlay(dc); break;
                case AreaOverlay.Patrol: DrawPatrolOverlay(dc); break;
                case AreaOverlay.Locations: DrawLocationsOverlay(dc); break;
            }
        }
    }

    // A hand-editable water overlay, once present, supersedes the mined rivers and lakes. The saltwater sea stays the
    // terrain detection (below sea level), drawn underneath, so the hand-drawn fresh water marries with the detected
    // sea into one hydrology overlay — the overlay carries rivers and lakes, the terrain carries the sea.
    // The saltwater sea as its own overlay, from the terrain grid (covers the island and the Z archipelago). A
    // hand-edited overlay's saltwater shapes are drawn under the same toggle, so the sea switch covers them too.
    private void DrawSeaOverlay(DrawingContext dc)
    {
        if (!_showSea) return;
        var seaPushed = _seaOpacity < 1.0;
        if (seaPushed) dc.PushOpacity(_seaOpacity);
        DrawSeaCore(dc);
        if (_waterOverlay is { } overlay) DrawEditableWater(dc, overlay, salt: true, fresh: false);
        if (seaPushed) dc.Pop();
    }

    // Freshwater (rivers and lakes) as its own overlay: the hand-edited overlay's fresh shapes if present, else the
    // mined outlines. Saltwater is handled by DrawSeaOverlay.
    private void DrawWaterOverlay(DrawingContext dc)
    {
        if (!_showWater || _features == null) return;
        var waterPushed = _waterOpacity < 1.0;
        if (waterPushed) dc.PushOpacity(_waterOpacity);
        if (_waterOverlay is { } overlay)
        {
            DrawEditableWater(dc, overlay, salt: false, fresh: true);
        }
        else
        {
            // Rivers: each river's water surface is mined as a closed, valley-filled outline — flooded out to its banks
            // from the terrain below the water line and bounded so it can't overspill — so fill it like a lake. Older
            // data (or a river whose valley couldn't be traced) carries a centreline instead, stroked at the river
            // mesh's real world width with round joins/caps.
            foreach (var w in _features.WaterBodies)
            {
                if (w.IsClosed || w.IsSaltwater || w.IsLand) continue;
                var pts = w.Points.Select(pt => WorldToScreen(new Vec3(pt.X, pt.Y, 0))).ToList();
                if (w.Filled)
                {
                    if (pts.Count >= 3) dc.DrawGeometry(RiverBrush, WaterFresh.Pen, PolyGeometry(pts, true));
                    continue;
                }

                if (pts.Count < 2) continue;
                var widthCm = w.Width > 0 ? w.Width : RiverWidthCm;
                var thickness = Math.Max(RiverMinPixels, WorldToPixels(new Vec3(w.Points[0].X, w.Points[0].Y, 0), widthCm));
                dc.DrawGeometry(null, new Pen(RiverBrush, thickness)
                {
                    LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round,
                }, PolyGeometry(pts, false));
            }

            // Lakes and reservoirs: filled from their own mined outline (the spline is the real shape).
            foreach (var w in _features.WaterBodies)
            {
                if (!w.IsClosed || w.IsSaltwater || w.IsLand) continue;
                var pts = w.Points.Select(pt => WorldToScreen(new Vec3(pt.X, pt.Y, 0))).ToList();
                if (pts.Count >= 3) dc.DrawGeometry(LakeFill, WaterFresh.Pen, PolyGeometry(pts, true));
            }
        }
        if (waterPushed) dc.Pop();
    }

    private void DrawThreatOverlay(DrawingContext dc)
    {
        if (!_showThreat || _features == null) return;
        var labels = _zoom >= 4.5;
        var threatPushed = _threatOpacity < 1.0;
        if (threatPushed) dc.PushOpacity(_threatOpacity);
        foreach (var z in _features.ThreatZones)
        {
            var at = new Vec3(z.X, z.Y, 0);
            var p = WorldToScreen(at);
            double rx = WorldToPixels(at, z.Rx), ry = WorldToPixels(at, z.Ry);
            if (Offscreen(p, Math.Max(rx, ry))) continue;
            var (pen, fill) = z.Tier switch
            {
                ThreatTier.High => ThreatHigh,
                ThreatTier.Medium => ThreatMedium,
                ThreatTier.Low => ThreatLow,
                _ => ThreatNone,
            };
            if (Math.Abs(z.Yaw) > 0.5 && Math.Abs(rx - ry) > 1)
            {
                dc.PushTransform(new RotateTransform(-z.Yaw, p.X, p.Y));
                dc.DrawEllipse(fill, pen, p, rx, ry);
                dc.Pop();
            }
            else dc.DrawEllipse(fill, pen, p, rx, ry);
            if (labels) Label(dc, Pretty(z.Settings), p, 4);
        }
        if (threatPushed) dc.Pop();
    }

    private void DrawHuntingOverlay(DrawingContext dc)
    {
        if (!_showHunting || _features == null) return;
        var labels = _zoom >= 4.5;
        var huntingPushed = _huntingOpacity < 1.0;
        if (huntingPushed) dc.PushOpacity(_huntingOpacity);
        foreach (var h in _features.HuntingAreas)
        {
            var at = new Vec3(h.X, h.Y, 0);
            var p = WorldToScreen(at);
            var r = WorldToPixels(at, h.R);
            if (Offscreen(p, r)) continue;
            var (pen, fill) = h.IsMutantDen ? HuntingDen : HuntingGame;
            dc.DrawEllipse(fill, pen, p, r, r);
            if (labels) Label(dc, Pretty(h.Biome), p, 4);
        }
        if (huntingPushed) dc.Pop();
    }

    private void DrawPatrolOverlay(DrawingContext dc)
    {
        if (!_showPatrol || _features == null) return;
        var patrolPushed = _patrolOpacity < 1.0;
        if (patrolPushed) dc.PushOpacity(_patrolOpacity);
        foreach (var route in _features.PatrolPaths)
        {
            var pts = route.Points.Select(pt => WorldToScreen(new Vec3(pt.X, pt.Y, 0))).ToList();
            if (pts.Count < 2 || pts.TrueForAll(pt => Offscreen(pt, 0))) continue;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(pts[0], false, false);
                c.PolyLineTo(pts.Skip(1).ToList(), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(null, PatrolPen, g);
            dc.DrawEllipse(PatrolDot, null, pts[0], 3, 3); // the sentry's post
        }
        if (patrolPushed) dc.Pop();
    }

    private void DrawLocationsOverlay(DrawingContext dc)
    {
        if (!_showLocations || _features == null) return;
        var locationsPushed = _locationsOpacity < 1.0;
        if (locationsPushed) dc.PushOpacity(_locationsOpacity);
        foreach (var loc in _features.Locations)
        {
            var p = WorldToScreen(new Vec3(loc.X, loc.Y, 0));
            if (Offscreen(p, 10)) continue;
            dc.DrawGeometry(LocationFill, MarkerOutline, Diamond(p, 4));
            if (_zoom >= 2.5) Label(dc, loc.Name, p, 5);
        }
        if (locationsPushed) dc.Pop();
    }

    private static StreamGeometry PolyGeometry(IReadOnlyList<Point> pts, bool closed)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(pts[0], closed, closed);
            c.PolyLineTo(pts.Skip(1).ToList(), true, true);
        }

        g.Freeze();
        return g;
    }

    private static StreamGeometry Diamond(Point p, double r)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(p.X, p.Y - r), true, true);
            c.PolyLineTo(new[] { new Point(p.X + r, p.Y), new Point(p.X, p.Y + r), new Point(p.X - r, p.Y) }, true, true);
        }
        g.Freeze();
        return g;
    }

    private bool Offscreen(Point p, double r) =>
        p.X + r < 0 || p.X - r > ActualWidth || p.Y + r < 0 || p.Y - r > ActualHeight;

    /// <summary>A readable label from a settings/biome asset name: drop the HTZ_/MTZ_/LTZ_/BD_ prefix, underscores to spaces.</summary>
    private static string Pretty(string name)
    {
        foreach (var prefix in new[] { "HTZ_", "MTZ_", "LTZ_", "BD_" })
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return name[prefix.Length..].Replace('_', ' ');
        return name.Replace('_', ' ');
    }

    /// <summary>Base-game sector grid, optional keypad sub-grid, and labels in each cell's top-left corner.</summary>
    private void DrawGrid(DrawingContext dc)
    {
        if (_grid == null || _projection == null || _gridStyle == GridStyle.Off) return;
        const int fine = SectorGrid.Sectors * SectorGrid.KeypadDivisions;
        var cellW = _grid.SectorWidth / SectorGrid.KeypadDivisions;
        var cellH = _grid.SectorHeight / SectorGrid.KeypadDivisions;
        var mapW = _projection.MapWidth;
        var mapH = _projection.MapHeight;

        var keypadLines = _gridStyle is not GridStyle.Sectors;
        var sectorLines = _gridStyle is GridStyle.Sectors or GridStyle.SectorsAndKeypads or GridStyle.Keypads;
        for (var i = 1; i < fine; i++)
        {
            var isSector = i % SectorGrid.KeypadDivisions == 0;
            Pen? pen = isSector && sectorLines ? SectorPen : keypadLines ? KeypadPen : null;
            if (pen == null) continue;
            dc.DrawLine(pen, ToScreen(i * cellW, 0), ToScreen(i * cellW, mapH));
            dc.DrawLine(pen, ToScreen(0, i * cellH), ToScreen(mapW, i * cellH));
        }

        var cellPx = cellW * Scale;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        switch (_gridStyle)
        {
            case GridStyle.Sectors or GridStyle.SectorsAndKeypads:
                var size = Math.Clamp(cellPx * 0.45, 12, 30);
                for (var row = 0; row < SectorGrid.Sectors; row++)
                for (var col = 0; col < SectorGrid.Sectors; col++)
                {
                    var name = new SectorGrid.Cell(col, row, 0, 0).Sector;
                    GridLabel(dc, name, ToScreen(col * _grid.SectorWidth, row * _grid.SectorHeight), size, dpi);
                }
                break;

            case GridStyle.Keypads or GridStyle.MapKeypads or GridStyle.MapKeypadsInverted:
                if (cellPx < 30) break; // too dense to read; zoom in
                var small = Math.Clamp(cellPx * 0.16, 10, 16);
                for (var fy = 0; fy < fine; fy++)
                for (var fx = 0; fx < fine; fx++)
                {
                    var name = _gridStyle == GridStyle.Keypads
                        ? new SectorGrid.Cell(fx / 3, fy / 3, fx % 3, fy % 3).Keypad
                        : SectorGrid.MapKeypadName(fx, fy, _gridStyle == GridStyle.MapKeypadsInverted);
                    GridLabel(dc, name, ToScreen(fx * cellW, fy * cellH), small, dpi);
                }
                break;
        }
    }

    private void GridLabel(DrawingContext dc, string text, Point topLeft, double size, double dpi)
    {
        if (topLeft.X > ActualWidth || topLeft.Y > ActualHeight || topLeft.X < -200 || topLeft.Y < -100) return;
        var halo = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, GridFace, size, GridHalo, dpi);
        var front = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, GridFace, size, GridText, dpi);
        var at = new Point(topLeft.X + 4, topLeft.Y + 2);
        if (_labelUpright != 0) dc.PushTransform(new RotateTransform(_labelUpright, at.X, at.Y));
        // A cheap outline: the dark copy offset in four directions keeps labels readable on any terrain.
        foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) }) dc.DrawText(halo, new Point(at.X + dx, at.Y + dy));
        dc.DrawText(front, at);
        if (_labelUpright != 0) dc.Pop();
    }

    private void Label(DrawingContext dc, string text, Point at, double offset)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFace, 11, Brushes.White,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var origin = new Point(at.X + offset + 3, at.Y - ft.Height / 2);
        if (_labelUpright != 0) dc.PushTransform(new RotateTransform(_labelUpright, at.X, at.Y));
        dc.DrawRoundedRectangle(LabelBack, null, new Rect(origin.X - 3, origin.Y - 1, ft.Width + 6, ft.Height + 2), 3, 3);
        dc.DrawText(ft, origin);
        if (_labelUpright != 0) dc.Pop();
    }

    private Brush BrushFor(string hex)
    {
        if (_brushes.TryGetValue(hex, out var b)) return b;
        try { b = Frozen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex))); }
        catch (FormatException) { b = Brushes.Gray; }
        _brushes[hex] = b;
        return b;
    }

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

    // ---------------------------------------------------------------- input

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var p = e.GetPosition(this);
        var (mx, my) = ToMapUnits(p);
        _zoom = Math.Clamp(_zoom + (e.Delta > 0 ? 0.5 : -0.5), 0, 8);
        // Keep the point under the cursor fixed while zooming.
        _cx = mx - (p.X - ActualWidth / 2) / Scale;
        _cy = my - (p.Y - ActualHeight / 2) / Scale;
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        var pos = e.GetPosition(this);
        // In an editor (annotations or water — one shared engine) the editor owns the left button: drag vertices, move
        // or draw shapes, pan on empty.
        if (ShapeActive && ShapeDown(pos, e.ClickCount)) { e.Handled = true; return; }
        _pressPlayer = PlayerNear(pos);
        // A player dot under the cursor wins; otherwise a vehicle icon may be the press target.
        _pressVehicle = _pressPlayer == null ? VehicleNear(pos) : null;
        if (e.ClickCount == 2 && _pressPlayer is { } dbl)
        {
            // A double-click on a dot activates it (open details); don't start a pan.
            _dragStart = null;
            PlayerActivated?.Invoke(dbl);
            e.Handled = true;
            return;
        }
        _dragStart = pos;
        _dragCenter = (_cx, _cy);
        _dragged = false;
        CaptureMouse();
        e.Handled = true;
    }
    private PlayerRecord? _pressPlayer;
    private VehicleRecord? _pressVehicle;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (ShapeActive && ShapeMove(p)) { e.Handled = true; return; }
        if (_dragStart is { } start && e.LeftButton == MouseButtonState.Pressed)
        {
            var d = p - start;
            if (Math.Abs(d.X) + Math.Abs(d.Y) > 3) _dragged = true;
            _cx = _dragCenter.X - d.X / Scale;
            _cy = _dragCenter.Y - d.Y / Scale;
            InvalidateVisual();
        }
        var near = MarkerNear(p);
        if (!ReferenceEquals(near, _hoverMarker)) { _hoverMarker = near; InvalidateVisual(); }
        Hover?.Invoke(WorldAt(p), near);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ReleaseMouseCapture();
        var p = e.GetPosition(this);
        if (ShapeActive && ShapeUp(p)) { e.Handled = true; return; }
        if (_dragStart != null && !_dragged)
        {
            // A click that landed on a player dot selects it, then a vehicle icon; otherwise it picks the map spot.
            if (_pressPlayer is { } pl && ReferenceEquals(PlayerNear(p), pl)) PlayerSelected?.Invoke(pl);
            else if (_pressVehicle is { } v && ReferenceEquals(VehicleNear(p), v)) VehicleSelected?.Invoke(v);
            else if (WorldAt(p) is { } w) Clicked?.Invoke(w, MarkerNear(p));
            SelectFriendAt(p);   // show the clicked friend's full status flag (or clear it when clicking empty)
            FishingClick(p);   // read-only: "what's biting here now" (no-op unless the fishing overlay is on)
        }
        _dragStart = null;
        _pressPlayer = null;
        _pressVehicle = null;
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        var p = e.GetPosition(this);
        // While editing, a right-click on a vertex deletes it (the context menu is suppressed in edit mode).
        if (_shapeEditMode && ShapeRightDown(p)) { e.Handled = true; return; }
        if (WorldAt(p) is { } w) ContextRequested?.Invoke(w, MarkerNear(p));
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        if (_hoverMarker != null) { _hoverMarker = null; InvalidateVisual(); }
        Hover?.Invoke(null, null);
    }

    private Vec3? WorldAt(Point p)
    {
        if (_projection == null) return null;
        var (mx, my) = ToMapUnits(p);
        return _projection.Contains(mx, my) ? _projection.ToWorld(mx, my) : null;
    }

    /// <summary>The visible marker within a few pixels of the point, if any.</summary>
    private MapMarker? MarkerNear(Point p)
    {
        MapMarker? best = null;
        var bestD = 9.0 * 9.0;
        foreach (var m in _markers)
        {
            var s = ToScreen(m.MapX, m.MapY);
            var d = (s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y);
            if (d < bestD) { bestD = d; best = m; }
        }
        return best;
    }

    /// <summary>The visible player dot within ~8px of the point (nearest wins), respecting the online/offline toggles.</summary>
    private PlayerRecord? PlayerNear(Point p)
    {
        if (_projection == null || _players == null || !(_showPlayers || _showOnline)) return null;
        PlayerRecord? best = null;
        var bestD = 8.0 * 8.0;
        foreach (var pl in _players)
        {
            if (pl.Location is not { } loc) continue;
            var online = _listedAt is { } at && pl.LastSeen >= at;
            if (online ? !_showOnline : !_showPlayers) continue;
            var (mx, my) = _projection.ToMap(loc.X, loc.Y);
            var s = ToScreen(mx, my);
            var d = (s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y);
            if (d < bestD) { bestD = d; best = pl; }
        }
        return best;
    }

    /// <summary>The visible vehicle icon within ~9px of the point (nearest wins); null when vehicles are hidden.</summary>
    private VehicleRecord? VehicleNear(Point p)
    {
        if (_projection == null || !_showVehicles) return null;
        VehicleRecord? best = null;
        var bestD = 9.0 * 9.0;
        foreach (var v in _vehicles)
        {
            var (mx, my) = _projection.ToMap(v.Location.X, v.Location.Y);
            var s = ToScreen(mx, my);
            var d = (s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y);
            if (d < bestD) { bestD = d; best = v; }
        }
        return best;
    }
}
