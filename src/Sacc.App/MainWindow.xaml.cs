using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Sacc.App.Game;
using Sacc.App.Infrastructure;
using Sacc.App.ViewModels;
using Sacc.Core;
using Sacc.Core.Intel;
using Sacc.Core.Model;

namespace Sacc.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel(
            confirm: msg => MessageBox.Show(this, msg, "SACC", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes,
            confirmSave: AskSaveKit,
            ownWindow: () => new WindowInteropHelper(this).Handle,
            confirmDontShowAgain: msg => ConfirmDialog.Ask(this, msg));
        DataContext = _vm;
        _vm.KitListRefresh = RefreshKitListKeepingScroll;
        _vm.AutosaveConfirm = () => AutosaveDialog.Ask(this);
        Infrastructure.KitFolderExpandedConverter.IsExpanded = name => !_vm.IsKitFolderCollapsed(name as string ?? "");
        ThemeManager.Apply(_vm.Theme);
        WireMap();
        WireMinimap();
        WirePalette();

        _vm.PlayerModeChanged += ApplyEditionLayout;
        ApplyEditionLayout(_vm.IsPlayerEdition);

        // Once the window is up, ask GitHub for a newer release (the setting can turn this off).
        Loaded += async (_, _) =>
        {
            RunFirstTimeSetup();   // asked once: whether to share your location, and which server to use
            await CheckForUpdatesAtStartupAsync();
        };
    }

    private double _rightBarWidth = 320, _leftPanelWidth = 270;

    // Player mode hides the admin right bar, so reclaim its columns; admin mode restores them.
    private void ApplyEditionLayout(bool player)
    {
        if (player)
        {
            if (RightBarCol.Width.Value > 0) _rightBarWidth = RightBarCol.Width.Value;
            RightGapCol.Width = new GridLength(0);
            RightBarCol.Width = new GridLength(0);
        }
        else
        {
            RightGapCol.Width = new GridLength(6);
            RightBarCol.Width = new GridLength(_rightBarWidth);
        }
    }

    private void ToggleLeftPanel_Click(object sender, RoutedEventArgs e)
    {
        if (LeftPanelCol.Width.Value > 0)
        {
            _leftPanelWidth = LeftPanelCol.Width.Value;
            LeftPanelCol.Width = new GridLength(0);
            LeftGapCol.Width = new GridLength(0);
        }
        else
        {
            LeftPanelCol.Width = new GridLength(_leftPanelWidth);
            LeftGapCol.Width = new GridLength(6);
        }
    }

    private void ToggleRightPanel_Click(object sender, RoutedEventArgs e)
    {
        if (RightBarCol.Width.Value > 0)
        {
            _rightBarWidth = RightBarCol.Width.Value;
            RightBarCol.Width = new GridLength(0);
            RightGapCol.Width = new GridLength(0);
        }
        else
        {
            RightBarCol.Width = new GridLength(_rightBarWidth);
            RightGapCol.Width = new GridLength(6);
        }
    }

    // ---- position minimap: watch the clipboard for SCUM's Ctrl+C coordinates and show them on an overlay map.

    private bool _restoringKitsTab;
    private ClipboardMonitor? _clipboard;
    private MinimapWindow? _minimap;
    private Vec3? _lastPos;
    private Attitude? _lastRot;   // orientation from the last copy that carried a rotator (null = none/stale)
    private System.Windows.Threading.DispatcherTimer? _autoCopy;

    // Flight mode: derive speeds/pitch from successive timestamped fixes and sound GPWS/stall warnings.
    private readonly FlightAudio _flightAudio = new();
    // Gentle chimes for shared-locations events (friend online/offline, imposter, Mayday, Need a Ride).
    private readonly EventAudio _eventAudio = new();
    private readonly System.Diagnostics.Stopwatch _flightClock = System.Diagnostics.Stopwatch.StartNew();
    private Vec3? _prevFlightPos;
    private double _prevFlightT;
    private double? _prevFlightCourse;   // last valid course, for the motion-estimated (coordinated-turn) bank
    private bool _airborne;
    private FlightAlarms _lastAlarms = FlightAlarms.None;   // last evaluated warnings, re-sounded when an audio toggle changes

    // System-wide hotkeys that toggle flight mode / auto Ctrl+C even while SCUM holds focus.
    private GlobalHotkeys? _hotkeys;

    private void WireMinimap()
    {
        _clipboard = new ClipboardMonitor();
        _clipboard.Changed += OnClipboardChanged;
        _autoCopy = new System.Windows.Threading.DispatcherTimer();
        _autoCopy.Tick += (_, _) => { if (_vm.MinimapEnabled && _vm.MinimapAutoCopy) _vm.TryAutoCopyPosition(); };
        _vm.MinimapChanged += ApplyMinimapSetting;
        _vm.HotkeysChanged += ApplyHotkeys;
        ApplyMinimapSetting();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // The HWND exists now, so global hotkeys can bind to it.
        _hotkeys = new GlobalHotkeys(new WindowInteropHelper(this).Handle);
        ApplyHotkeys();
    }

    // (Re)register the global hotkeys from settings — on startup and whenever a binding changes. A combo Windows
    // refuses (already owned by another app) is surfaced via HotkeyStatus so a bound-but-dead key is never a silent
    // no-op (S-002). Each hotkey also turns the minimap on when enabling, so the toggle always does something visible.
    private void ApplyHotkeys()
    {
        if (_hotkeys == null) return;
        _hotkeys.Clear();
        var failed = new List<string>();

        Register(_vm.HotkeyFlightMode, "flight mode", ToggleFlightModeHotkey);
        Register(_vm.HotkeyAutoCopy, "auto Ctrl+C", ToggleAutoCopyHotkey);
        Register(_vm.HotkeyZoomIn, "zoom in", () => NudgeZoomHotkey(+1));
        Register(_vm.HotkeyZoomOut, "zoom out", () => NudgeZoomHotkey(-1));
        Register(_vm.HotkeyGodMode, "god mode", () => _vm.GodMode = !_vm.GodMode);
        Register(_vm.HotkeyImmortality, "invincible", () => _vm.Immortality = !_vm.Immortality);
        Register(_vm.HotkeyInfiniteAmmo, "infinite ammo", () => _vm.InfiniteAmmo = !_vm.InfiniteAmmo);

        _vm.HotkeyStatus = failed.Count == 0 ? "" : "In use by another app: " + string.Join("; ", failed);

        void Register(string text, string label, Action action)
        {
            if (!Sacc.Core.Hotkey.TryParse(text, out var hk)) return;   // unbound / unparseable: nothing to register
            if (!_hotkeys!.TryRegister(hk, action)) failed.Add($"{hk.Format()} ({label})");
        }
    }

    private void ToggleFlightModeHotkey()
    {
        var on = !_vm.FlightMode;
        if (on && !_vm.MinimapEnabled) _vm.MinimapEnabled = true;   // flight HUD needs the minimap on
        _vm.FlightMode = on;
    }

    private void ToggleAutoCopyHotkey()
    {
        var on = !_vm.MinimapAutoCopy;
        if (on && !_vm.MinimapEnabled) _vm.MinimapEnabled = true;   // auto-updating needs the minimap on
        _vm.MinimapAutoCopy = on;
    }

    // Step the minimap zoom and, when the overlay is on screen, re-center at the new zoom so the change shows at once.
    // Off screen it just updates the stored zoom (applied next time the minimap is shown). MinimapZoom clamps to 0..8.
    private void NudgeZoomHotkey(double delta)
    {
        _vm.MinimapZoom += delta;
        if (_minimap != null && _lastPos is { } p) _minimap.MoveTo(p, _vm.MinimapZoom, _vm.MinimapRotate);
    }

    private void ClearFlightHotkey_Click(object sender, RoutedEventArgs e) => _vm.HotkeyFlightMode = "";
    private void ClearAutoCopyHotkey_Click(object sender, RoutedEventArgs e) => _vm.HotkeyAutoCopy = "";
    private void ClearZoomInHotkey_Click(object sender, RoutedEventArgs e) => _vm.HotkeyZoomIn = "";
    private void ClearZoomOutHotkey_Click(object sender, RoutedEventArgs e) => _vm.HotkeyZoomOut = "";

    // Start/stop the auto Ctrl+C timer to match the current settings.
    private void ApplyAutoCopy()
    {
        if (_autoCopy == null) return;
        if (_vm.MinimapEnabled && _vm.MinimapAutoCopy)
        {
            _autoCopy.Interval = TimeSpan.FromSeconds(Math.Max(1, _vm.MinimapAutoCopySeconds));
            _autoCopy.Start();
        }
        else _autoCopy.Stop();
    }

    private void OnClipboardChanged()
    {
        if (!_vm.MinimapEnabled) return;
        if (GameLink.ClipboardBusy) return;                       // SACC is mid send/capture — not a player Ctrl+C
        var text = GameLink.TryGetClipboardText();
        if (text == null || text == GameLink.LastSelfWrite) return;
        if (!Parsing.TryParseLabeledLocation(text, out var loc)) return;
        Attitude? rot = Parsing.TryParseRotation(text, out var r) ? r : null;
        _ = ShowPositionAsync(loc, rot);
    }

    private async System.Threading.Tasks.Task ShowPositionAsync(Vec3 loc, Attitude? rot = null)
    {
        _vm.CurrentPosition = loc;   // feed location sharing even if the minimap map isn't loaded
        EnsureMinimap();
        await EnsureMinimapMapAsync();
        if (!_minimap!.HasMap) return;                            // map couldn't load (offline, first run)
        ApplyMapLayers(_minimap.Map);                             // mirror the main map's layers before showing
        _lastPos = loc;
        _lastRot = rot;
        _minimap.MoveTo(loc, _vm.MinimapZoom, _vm.MinimapRotate);
        PushAltitude(loc);
        UpdateFlight(loc, rot);
        if (_vm.MinimapMode == MinimapMode.Always) _minimap.ShowSteady();
        else _minimap.Pulse(_vm.MinimapFadeSeconds);
    }

    private async void ApplyMinimapSetting()
    {
        ApplyAutoCopy();
        if (!_vm.MinimapEnabled) { _flightAudio.Stop(); _minimap?.HideNow(); return; }
        EnsureMinimap();
        await EnsureMinimapMapAsync();
        if (_minimap!.HasMap)
        {
            ApplyMapLayers(_minimap.Map);
            if (_lastPos is { } p) { _minimap.MoveTo(p, _vm.MinimapZoom, _vm.MinimapRotate); PushAltitude(p); }  // re-apply zoom/rotate on setting change
        }
        ApplyMinimapRangeRings();
        RefreshFlightMode();
        if (_vm.MinimapMode == MinimapMode.Always) _minimap.ShowSteady();
        else _minimap.HideNow();                                  // On-copy: stay hidden until a Ctrl+C arrives
    }

    /// <summary>Process a new position fix for flight mode: derive instruments, evaluate warnings, drive audio.</summary>
    private void UpdateFlight(Vec3 loc, Attitude? rot = null)
    {
        if (_minimap == null) return;
        _minimap.SetFlightMode(_vm.FlightMode);
        if (!_vm.FlightMode) { _flightAudio.Stop(); _prevFlightPos = null; _prevFlightCourse = null; _airborne = false; return; }

        var now = _flightClock.Elapsed.TotalSeconds;
        var dt = now - _prevFlightT;
        var dyn = _prevFlightPos is { } prev
            ? FlightDynamics.From(prev, _prevFlightT, loc, now)
            : FlightDynamics.Invalid;
        _prevFlightPos = loc;
        _prevFlightT = now;

        // "Estimate from motion" bank: infer a coordinated-turn bank from how fast the course is turning. Needs two
        // successive valid courses; a gap (invalid dyn) breaks the chain so we never infer a turn across stale fixes.
        double? inferredBank = null;
        if (dyn.Valid)
        {
            if (_prevFlightCourse is { } pc && dt > 0)
            {
                var diff = ((dyn.CourseDeg - pc + 540.0) % 360.0) - 180.0;   // [-180,180], + = turning right
                inferredBank = CoordinatedTurn.BankDegrees(dyn.GroundSpeedKmh, diff / dt);
            }
            _prevFlightCourse = dyn.CourseDeg;
        }
        else _prevFlightCourse = null;

        var ground = _vm.MapTerrainGrid?.At(loc.X, loc.Y);
        var aglM = Sacc.Core.Altitude.AglMetres(loc.Z, ground);
        var mslM = Sacc.Core.Altitude.MslMetres(loc.Z);
        _minimap.SetFlight(dyn, aglM, mslM, rot, inferredBank, _vm.FlightAttitudeFromMotion);

        _airborne = ComputeAirborne(aglM, dyn);
        // Unknown airspeed/ground speed (no valid fix pair yet) must never trip the stall or the stopped-landing
        // inhibit, so pass +inf; likewise an unknown vertical speed must never trip sink rate, so pass 0 (level).
        var airspeed = dyn.Valid ? dyn.AirspeedKmh : double.PositiveInfinity;
        var groundSpeed = dyn.Valid ? dyn.GroundSpeedKmh : double.PositiveInfinity;
        var vSpeed = dyn.Valid ? dyn.VerticalSpeedMs : 0.0;
        var sinkWarnMs = Sacc.Core.Units.FpmToMs(_vm.FlightSinkRateWarnFpm);
        var alarms = FlightAlarms.Evaluate(aglM, airspeed, groundSpeed, vSpeed, _airborne,
                                           _vm.FlightTerrainWarnAglM, _vm.FlightStallSpeedKmh, sinkWarnMs,
                                           _vm.FlightLandingInhibitAglM);
        // Predictive terrain: project the flight path over the look-ahead and check the ground along it. Needs a valid
        // fix pair (for velocity) and the height grid; otherwise it stays silent (S-002).
        var terrain = false;
        if (_airborne && dyn.Valid && _vm.MapTerrainGrid is { } grid)
        {
            Func<double, double, double?> groundM = (xM, yM) =>
                grid.At(xM * 100, yM * 100) is { } cm ? cm / 100.0 : null;
            var course = dyn.CourseDeg * Math.PI / 180.0;
            var gsMs = dyn.GroundSpeedKmh / 3.6;
            var predicted = TerrainPrediction.Evaluate(groundM, loc.X / 100.0, loc.Y / 100.0, loc.Z / 100.0,
                                                       gsMs * Math.Sin(course), gsMs * Math.Cos(course), dyn.VerticalSpeedMs,
                                                       lookaheadS: _vm.FlightLookaheadS, clearanceM: _vm.FlightClearanceM);
            terrain = predicted.Warn;
        }
        _lastAlarms = alarms.WithTerrain(terrain);
        ApplyFlightAudio();
    }

    // Sound the last-evaluated alarms, each gated by its own on/off toggle and the master audio switch. Called on
    // every fix and when an audio toggle changes, so muting a sound takes effect at once.
    private void ApplyFlightAudio()
    {
        var a = _lastAlarms;
        // Pull up is derived from the raw alarms (a muted sink-rate or terrain callout still counts toward it) and is
        // silenced by the terrain/pull-up toggle.
        // The terrain callout still sounds during a stall; only pull up is held back (FlightAlarms.PullUp).
        var audible = new FlightAlarms(
            a.Altitude && _vm.FlightAltitudeAudio,
            a.Terrain && _vm.FlightTerrainAudio,
            a.SinkRate && _vm.FlightSinkRateAudio,
            a.Stall && _vm.FlightStallAudio,
            a.PullUp && _vm.FlightTerrainAudio);
        _flightAudio.Apply(audible, _vm.FlightAudioEnabled);
    }

    // Airborne latch with hysteresis so neither warning fires while on the ground. With a terrain grid, "airborne"
    // means clearly above the ground; without one, infer it from airspeed (fast = flying, near-stationary = landed).
    private bool ComputeAirborne(double? aglM, FlightDynamics d)
    {
        if (aglM is { } agl)
        {
            if (agl > 15) _airborne = true;
            else if (agl < 8) _airborne = false;
        }
        else if (d.Valid)
        {
            if (d.AirspeedKmh > 90) _airborne = true;
            else if (d.AirspeedKmh < 5) _airborne = false;
        }
        return _airborne;
    }

    /// <summary>Apply a flight-mode setting change without a new fix: toggle the HUD, refresh from the last fix, mute audio when off.</summary>
    private void RefreshFlightMode()
    {
        if (_minimap == null) return;
        _minimap.SetFlightMode(_vm.FlightMode);
        if (!_vm.FlightMode) { _flightAudio.Stop(); _lastAlarms = FlightAlarms.None; _prevFlightPos = null; _prevFlightCourse = null; _airborne = false; return; }
        if (_lastPos is { } p)
        {
            var ground = _vm.MapTerrainGrid?.At(p.X, p.Y);
            // No new fix here, so no fresh motion estimate; the next real fix refreshes pitch/bank/heading.
            _minimap.SetFlight(FlightDynamics.Invalid,
                Sacc.Core.Altitude.AglMetres(p.Z, ground), Sacc.Core.Altitude.MslMetres(p.Z),
                _lastRot, null, _vm.FlightAttitudeFromMotion);
        }
        // A sound toggle (master or per-alarm) routes here via MinimapChanged; re-sound the current alarms at once.
        ApplyFlightAudio();
    }

    /// <summary>Feed the minimap the player's altitude at <paramref name="loc"/>: MSL from Z, AGL from the terrain grid.</summary>
    private void PushAltitude(Vec3 loc)
    {
        if (_minimap == null) return;
        var ground = _vm.MapTerrainGrid?.At(loc.X, loc.Y);
        _minimap.SetAltitude(Sacc.Core.Altitude.MslMetres(loc.Z), Sacc.Core.Altitude.AglMetres(loc.Z, ground), _vm.Settings.HeightUnit);
    }

    private async System.Threading.Tasks.Task EnsureMinimapMapAsync()
    {
        if (_minimap == null) return;
        if (_vm.MapTemplate == null) await _vm.EnsureMapLoadedAsync();
        // (Re)point the minimap at a base template; the layer stack (ApplyMapLayers → BaseLayers) is what actually
        // draws it, so this is only the fallback template. Use the Map tab's active type to match.
        if (_vm.MapTemplate is { } t && _vm.ActiveTileTemplate is { } tiles)
            _minimap.SetMap(t, tiles, _vm.MapDataService);
    }

    private void EnsureMinimap()
    {
        if (_minimap != null) return;
        _minimap = new MinimapWindow();
        var s = _vm.Settings;
        if (s.MinimapSize > 50) { _minimap.Width = s.MinimapSize; _minimap.Height = s.MinimapSize; }
        if (s.MinimapLeft >= 0 && s.MinimapTop >= 0) { _minimap.Left = s.MinimapLeft; _minimap.Top = s.MinimapTop; }
        else
        {
            var wa = SystemParameters.WorkArea;
            _minimap.Left = wa.Right - _minimap.Width - 16;
            _minimap.Top = wa.Top + 16;
        }
        _minimap.OnHidden += () => _vm.MinimapEnabled = false;    // the ✕ turns the feature off
        // Same live data the main map binds once; layer toggles/markers refresh via ApplyMapLayers.
        _minimap.Map.Players = _vm.Players;
        _minimap.Map.Bookmarks = _vm.Bookmarks;
        _minimap.Map.Flags = _vm.Flags;
        ApplyMinimapRangeRings();
    }

    /// <summary>Push the range-ring plan (toggle + radii) onto the minimap; the rings follow the self marker.</summary>
    private void ApplyMinimapRangeRings()
    {
        if (_minimap == null) return;
        _minimap.Map.ShowRangeRings = _vm.MinimapRangeRings;
        _minimap.Map.RangeRingRadiiCm = _vm.MinimapRangeRingRadiiCm;
    }

    // ---- Map tab: the MapView is a plain control fed from the view model.

    private void WireMap()
    {
        MapCanvas.Data = _vm.MapDataService;
        MapCanvas.Players = _vm.Players;
        MapCanvas.Bookmarks = _vm.Bookmarks;
        MapCanvas.Flags = _vm.Flags;
        MapCanvas.Hover += _vm.MapHovered;
        MapCanvas.Clicked += _vm.MapPointPicked;
        MapCanvas.ContextRequested += _vm.MapPointPicked;
        MapCanvas.PlayerSelected += p => _vm.SelectPlayerFromMap(p);
        MapCanvas.PlayerActivated += p => { _vm.SelectPlayerFromMap(p); OpenPlayerDetails(); };
        MapCanvas.VehicleSelected += v => _vm.SelectVehicleFromMap(v);
        _vm.MapChanged += SyncMap;
        _vm.MapGoRequested += (world, zoom) => MapCanvas.CenterOn(world.X, world.Y, zoom);
        // One selected player, highlighted on every map; a list/UI selection of an online player recentres.
        _vm.SelectedPlayerChanged += () =>
        {
            MapCanvas.SelectedPlayer = _vm.SelectedPlayer;
            if (_minimap != null) _minimap.Map.SelectedPlayer = _vm.SelectedPlayer;
        };
        _vm.CenterOnPlayerRequested += p => { if (p.Location is { } l) MapCanvas.CenterOn(l.X, l.Y); };
        // One selected vehicle, highlighted on every map; "Show on map" recentres on it.
        _vm.SelectedVehicleChanged += () =>
        {
            MapCanvas.SelectedVehicle = _vm.SelectedVehicle;
            if (_minimap != null) _minimap.Map.SelectedVehicle = _vm.SelectedVehicle;
        };
        _vm.CenterOnVehicleRequested += v => MapCanvas.CenterOn(v.Location.X, v.Location.Y);

        // One shared map editor drives both the water overlay (dev) and the annotations layer. The canvas reports edits
        // back through generic Shape* events; we route each to whichever editor is active (they're mutually exclusive).
        MapCanvas.ShapeEdited += () => { if (_vm.MapWaterEditMode) _vm.WaterEdited(); else if (_vm.MapAnnotateMode) _vm.AnnotationEdited(); };
        MapCanvas.ShapeSelectionChanged += a => { if (_vm.MapWaterEditMode) _vm.WaterSelectedFromMap(a); else if (_vm.MapAnnotateMode) _vm.AnnotationSelectedFromMap(a); };
        MapCanvas.ShapeDrawEnded += () => { if (_vm.MapWaterEditMode) _vm.OnWaterDrawEnded(); else if (_vm.MapAnnotateMode) _vm.OnAnnotationDrawEnded(); };
        MapCanvas.ShapeUndoRequested += () => { if (_vm.MapWaterEditMode) _vm.UndoWater(); else if (_vm.MapAnnotateMode) _vm.UndoAnnotation(); };
        MapCanvas.ShapeRedoRequested += () => { if (_vm.MapWaterEditMode) _vm.RedoWater(); else if (_vm.MapAnnotateMode) _vm.RedoAnnotation(); };
        // Fishing map (read-only): legend selection highlights on the map; a water click says what's biting there.
        _vm.FishSelectPush += f => { MapCanvas.SelectedFish = f; if (_guidebook != null) _guidebook.Map.SelectedFish = f; };
        MapCanvas.FishWaterClicked += _vm.FishWaterPicked;
        _vm.SharedLocationsChanged += SyncMap;   // redraw friends on the map (and minimap) as positions arrive
        _vm.FriendDeparted += d => ShowMapNotice(d.Message);   // flash a fading notice when a friend stops sharing
        _vm.ShareAlerted += PlayShareAlert;                    // gentle chime on online/offline/imposter/distress events
        _vm.WatchboxAlerted += OnWatchboxAlerted;              // Phase D: a player crossed a watched area's edge
        _vm.PatternBreakAlerted += OnPatternBreakAlerted;      // Phase E3: a player broke their pattern of life
        _vm.WaterEditPush += PushWaterEdit;
        _vm.WaterSelectPush += f => MapCanvas.SelectedShape = f;
        _vm.AnnotationEditPush += PushAnnotationEdit;
        _vm.AnnotationSelectPush += a => MapCanvas.SelectedShape = a;
        PushWaterEdit();
        PushAnnotationEdit();

        MissionCanvas.Data = _vm.MapDataService;
        MissionCanvas.Players = _vm.Players;
        MissionCanvas.Clicked += (world, _) => _vm.MissionMapClicked(world, MissionCanvas.PixelDistance);
        _vm.MissionGoRequested += (world, radius) => MissionCanvas.Frame(world.X, world.Y, radius);

        var tabs = (TabControl)MapTab.Parent;
        tabs.SelectionChanged += async (_, e) =>
        {
            // SelectionChanged bubbles up from lists inside tabs too; only react to the tab strip itself.
            if (e.OriginalSource != tabs) return;

            // Leaving the Kits tab with unsaved kit edits: ask first; Cancel keeps you on the tab.
            if (!_restoringKitsTab && e.RemovedItems.Contains(KitsTab) && _vm.KitEditorDirty)
            {
                if (!_vm.FlushKitEditsForNavigation())
                {
                    _restoringKitsTab = true;
                    try { tabs.SelectedItem = KitsTab; } finally { _restoringKitsTab = false; }
                    return;
                }
            }

            if (tabs.SelectedItem == MapTab || tabs.SelectedItem == MissionTab)
            {
                await _vm.EnsureMapLoadedAsync();
                // After layout: framing needs the map's size.
                if (tabs.SelectedItem == MissionTab) _ = Dispatcher.BeginInvoke(_vm.FrameSelectedPhase, System.Windows.Threading.DispatcherPriority.Background);
            }
        };
    }

    /// <summary>Push the main map's layer state (same toggles, markers and data as the Map tab) onto a map view.</summary>
    private void ApplyMapLayers(Map.MapView v, bool fishing = false)
    {
        v.Categories = _vm.MapCategoryLookup;
        v.Markers = _vm.VisibleMapMarkers;
        v.PlayersListedAt = _vm.PlayersListedAt;
        v.ShowOnline = _vm.MapShowOnline;
        v.ShowPlayers = _vm.MapShowPlayers;
        v.MarkerAgeFade = _vm.MarkerAgeFade;   // dim stale player/friend markers by age (null = off)
        v.HighlightPlayerIds = _vm.SpotlightPlayerIds;   // ring the players inside the selected area (Phase D targeting)
        v.Heat = _vm.MapHeat;                            // player presence heatmap over the observation log (Phase E)
        v.Los = _vm.MapLos;                              // line-of-sight overlay (Phase F)
        v.Viewshed = _vm.MapViewshed;                    // viewshed sweep overlay (Phase F)
        v.HistoricMode = _vm.MapHistoricMode;  // time-slider replay: hide live markers, draw the as-of snapshot
        if (_vm.MapHistoricMode)
        {
            v.HistoricAsOf = _vm.MapAsOf;
            v.HistoricSnapshot = _vm.MapHistoricSnapshot;
        }
        v.ShowFlags = _vm.MapShowFlags;
        v.Vehicles = _vm.MapVehicles;
        v.ShowVehicles = _vm.MapShowVehicles;
        v.LabelVehicleIds = _vm.MapVehicleIdFilter.Length > 0;
        v.Tracks = _vm.MapTracks;
        v.ShowTracks = _vm.MapShowTracks;
        v.ShowBookmarks = _vm.MapShowBookmarks;
        v.Features = _vm.MapFeatures;
        v.ShowThreatZones = _vm.MapShowThreatZones;
        v.ShowHuntingAreas = _vm.MapShowHuntingAreas;
        v.ShowPatrolPaths = _vm.MapShowPatrolPaths;
        v.ShowLocations = _vm.MapShowLocations;
        v.ShowWater = _vm.MapShowWater;
        v.ShowSea = _vm.MapShowSea;
        v.TracksOpacity = _vm.OverlayOpacity("tracks");
        v.ThreatOpacity = _vm.OverlayOpacity("threat");
        v.HuntingOpacity = _vm.OverlayOpacity("hunting");
        v.PatrolOpacity = _vm.OverlayOpacity("patrol");
        v.LocationsOpacity = _vm.OverlayOpacity("locations");
        v.WaterOpacity = _vm.OverlayOpacity("water");
        v.SeaOpacity = _vm.OverlayOpacity("sea");
        v.BookmarksOpacity = _vm.OverlayOpacity("bookmarks");
        v.SetAreaOverlayOrder(_vm.AreaOverlayOrderBottomFirst);   // the order the area fills stack in
        v.WaterOverlay = _vm.WaterLayer;   // the editable overlay supersedes the mined water when present
        v.Annotations = _vm.AnnotationsLayer;   // your hand-drawn areas and paths
        v.ShowAnnotations = _vm.MapShowAnnotations;
        v.AnnotationsOpacity = _vm.OverlayOpacity("annotations");
        v.ShowFishing = fishing && _vm.MapShowFishing;   // the fish overlay lives on the Fishing Guidebook's map only
        v.FishSet = _vm.MapFishSpecies;
        v.FishTint = _vm.FishTint;
        v.FishScatter = _vm.FishScatter;
        v.FishHour = _vm.FishHour;
        v.SelectedFish = _vm.SelectedFishSpecies?.Model;
        v.Terrain = _vm.MapTerrainGrid;
        v.ShowTemperature = _vm.MapShowTemperature;   // only used if BaseLayers is empty (fallback)
        v.BaseLayers = BuildBaseLayers();             // stacked tile types + temperature; the minimap mirrors it too
        v.GridStyle = _vm.MapGrid;
        v.SelectedPlayer = _vm.SelectedPlayer;
        v.SelectedVehicle = _vm.SelectedVehicle;
        v.SharedPlayers = _vm.SharedMarkers;
        v.ShowMessageFlags = _vm.ShareShowMessageFlags;
    }

    /// <summary>Play/pause the time-slider replay sweep (the VM owns the timer and advances the as-of time).</summary>
    private void ReplayToggle_Click(object sender, RoutedEventArgs e) => _vm.ToggleReplay();

    /// <summary>Push the water editor's state onto the shared map editor: the water layer is the display layer and, while
    /// water editing is on, the edit target (new shapes come out as water). Water editing wins when its mode is on.</summary>
    private void PushWaterEdit()
    {
        MapCanvas.WaterOverlay = _vm.WaterLayer;
        if (_vm.MapWaterEditMode)
        {
            MapCanvas.EditTarget = _vm.WaterLayer;
            MapCanvas.NewShapeIsWater = true;
            MapCanvas.ShapeEditMode = true;
            MapCanvas.ShapeDraw = _vm.MapWaterDrawMode;
        }
        else if (!_vm.MapAnnotateMode)
        {
            MapCanvas.ShapeEditMode = false;
            MapCanvas.ShapeDraw = Map.MapView.ShapeDrawMode.None;
        }
    }

    /// <summary>Push the annotation editor's state onto the shared map editor: the annotations layer is the display layer
    /// and, while annotation editing is on, the edit target (new shapes come out as plain annotations).</summary>
    private void PushAnnotationEdit()
    {
        MapCanvas.Annotations = _vm.AnnotationsLayer;
        if (_vm.MapAnnotateMode)
        {
            MapCanvas.EditTarget = _vm.AnnotationsLayer;
            MapCanvas.NewShapeIsWater = false;
            MapCanvas.ShapeEditMode = true;
            MapCanvas.ShapeDraw = _vm.MapAnnotationDrawMode;
        }
        else if (!_vm.MapWaterEditMode)
        {
            MapCanvas.ShapeEditMode = false;
            MapCanvas.ShapeDraw = Map.MapView.ShapeDrawMode.None;
        }
    }

    // ---- player pop-outs: a single reused details window and the full-table database window.

    private PlayerDetailsWindow? _details;
    private void OpenPlayerDetails()
    {
        if (_details is not { IsLoaded: true })
        {
            _details = new PlayerDetailsWindow { Owner = this, DataContext = _vm };
            _details.Closed += (_, _) => _details = null;
        }
        _details.Show();
        _details.Activate();
    }

    private PlayerDatabaseWindow? _database;
    private void OpenPlayerDatabase()
    {
        if (_database is not { IsLoaded: true })
        {
            _database = new PlayerDatabaseWindow { Owner = this, DataContext = _vm, OpenPlayer = OpenPlayerDetails };
            _database.Closed += (_, _) => _database = null;
        }
        _database.Show();
        _database.Activate();
    }

    private void PlayerDatabase_Click(object sender, RoutedEventArgs e) => OpenPlayerDatabase();

    // ---- Developer Options: a pop-up window with the Options and Console tabs.
    private DeveloperWindow? _developer;
    private void OpenDeveloper(bool console)
    {
        if (_developer is not { IsLoaded: true })
        {
            _developer = new DeveloperWindow(_vm) { Owner = this };
            _developer.Closed += (_, _) => _developer = null;
        }
        if (console) _developer.ShowConsole();
        _developer.Show();
        _developer.Activate();
    }

    private void DeveloperOptions_Click(object sender, RoutedEventArgs e) => OpenDeveloper(console: false);

    // ---- Settings: one window with a tab per category. The header's Settings menu opens it on the category picked.
    private SettingsWindow? _settings;
    private void OpenSettings(string? category = null)
    {
        if (_settings is not { IsLoaded: true })
        {
            _settings = new SettingsWindow(_vm) { Owner = this };
            _settings.Closed += (_, _) => _settings = null;
        }
        if (category is not null) _settings.ShowCategory(category);
        _settings.Show();
        _settings.Activate();
    }

    private void SettingsMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || Resources["SettingsMenu"] is not System.Windows.Controls.ContextMenu menu) return;
        menu.DataContext = DataContext;   // context menus don't inherit the window's DataContext (S-007)
        menu.PlacementTarget = button;
        menu.IsOpen = true;
    }

    private void SettingsCategory_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem item) OpenSettings(item.Tag as string);
    }

    // ---- Header dropdowns (Tools, Help): each button's Tag names its ContextMenu resource.
    private void HeaderMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string key) return;
        if (Resources[key] is not System.Windows.Controls.ContextMenu menu) return;
        menu.DataContext = DataContext;   // context menus don't inherit the window's DataContext (S-007)
        menu.PlacementTarget = button;
        menu.IsOpen = true;
    }

    private void FishingGuidebook_Click(object sender, RoutedEventArgs e) => OpenFishingGuidebook();

    // ---- Fishing Guidebook: a popout with its own map, fed the same layers as the main map. It always shows the sea
    // and freshwater under the fish overlay, so it reads correctly even when those layers are hidden on the main map.
    private FishingGuidebookWindow? _guidebook;

    private async void OpenFishingGuidebook()
    {
        if (_guidebook is not { IsLoaded: true })
        {
            _guidebook = new FishingGuidebookWindow(_vm);
            _guidebook.Map.Data = _vm.MapDataService;
            _guidebook.Map.Players = _vm.Players;
            _guidebook.Map.Bookmarks = _vm.Bookmarks;
            _guidebook.Map.Flags = _vm.Flags;
            _guidebook.Map.FishWaterClicked += _vm.FishWaterPicked;   // a click on any water says what's biting there
            _guidebook.Show();
        }
        _guidebook.Activate();
        await _vm.EnsureMapLoadedAsync();
        FeedGuidebook();
    }

    private void FeedGuidebook()
    {
        if (_guidebook is not { } g) return;
        if (_vm.MapTemplate is { } t && _vm.ActiveTileTemplate is { } tiles) g.Map.SetMap(t, tiles);
        ApplyMapLayers(g.Map, fishing: true);
        g.Map.ShowWater = true;   // the guidebook always shows the sea and freshwater under the fish overlay
        g.Map.ShowSea = true;
    }

    private void HelpDocument_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem item || item.Tag is not string file) return;
        var path = System.IO.Path.Combine(AppContext.BaseDirectory, file);
        if (!System.IO.File.Exists(path))
        {
            System.Windows.MessageBox.Show(this, $"{file} isn't in the SACC folder ({AppContext.BaseDirectory}). Reinstall SACC to restore it.",
                "Document missing", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, $"Couldn't open {file}: {ex.Message}", "Couldn't open document",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ---- Command palette (Ctrl+K): the view-model raises NavigateRequested with a target; map it to a tab.
    // The Console is not a tab: it lives in the Developer Options window.
    private void WirePalette()
    {
        _vm.NavigateRequested += target =>
        {
            if (target == "Console") { OpenDeveloper(console: true); return; }
            if (target == "Settings") { OpenSettings(); return; }
            if (target == "FishingGuidebook") { OpenFishingGuidebook(); return; }
            MainTabs.SelectedItem = target switch
            {
                "Kits" => KitsTab,
                "Spawner" => SpawnerTab,
                "Missions" => MissionTab,
                "Macros" => MacrosTab,
                "Log" => LogTab,
                "TacHUD" => TacHudTab,
                _ => MapTab,
            };
        };
        _vm.PanelRequested += SelectPanel;
        _vm.PaletteToggled += open =>
        {
            if (open) Dispatcher.BeginInvoke(() => { PaletteBox.Focus(); PaletteBox.SelectAll(); });
        };
    }

    // Deep-link from the palette into a sub-panel: reveal the hosting panel if collapsed, then select the inner tab.
    // The view switch itself already happened via NavigateRequested.
    private void SelectPanel(string view, string panel)
    {
        switch (view)
        {
            case "Map":
                if (panel is "Players" or "Vehicles")   // the right bar
                {
                    if (RightBarCol.Width.Value <= 0) ToggleRightPanel_Click(this, new RoutedEventArgs());
                    SelectTabByHeader(RightBar, panel);
                }
                else                                     // the left tool tabs
                {
                    if (LeftPanelCol.Width.Value <= 0) ToggleLeftPanel_Click(this, new RoutedEventArgs());
                    SelectTabByHeader(MapLeftTabs, panel);
                }
                break;
            case "Spawner": SelectTabByHeader(SpawnerTabs, panel); break;
            case "Missions": SelectTabByHeader(MissionInnerTabs, panel); break;
        }
    }

    // Select the tab whose header text matches, skipping any that are hidden (edition/dev-gated).
    private static void SelectTabByHeader(TabControl tabs, string header)
    {
        foreach (var item in tabs.Items)
            if (item is TabItem { Visibility: Visibility.Visible } ti && ti.Header as string == header)
            {
                tabs.SelectedItem = ti;
                return;
            }
    }

    private void PaletteBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down: _vm.MovePaletteSelection(1); PaletteList.ScrollIntoView(PaletteList.SelectedItem); e.Handled = true; break;
            case Key.Up: _vm.MovePaletteSelection(-1); PaletteList.ScrollIntoView(PaletteList.SelectedItem); e.Handled = true; break;
            case Key.Enter: _vm.ActivateSelectedPalette(); e.Handled = true; break;
            case Key.Escape: _vm.PaletteOpen = false; e.Handled = true; break;   // keep Esc from reaching StopCommand
        }
    }

    private void PaletteList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (PaletteList.SelectedItem is PaletteEntry entry) _vm.ActivatePalette(entry);
    }

    private void PlayersBar_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement((System.Windows.Controls.DataGrid)sender, (DependencyObject)e.OriginalSource) is DataGridRow)
            OpenPlayerDetails();
    }

    // Right-click selects the row before its context menu opens, so "Show last location" acts on it.
    private void PlayerRow_RightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGridRow row) row.IsSelected = true;
    }

    // Same, for the Vehicles bar: right-click selects the row so "Show on map" acts on it.
    private void VehicleRow_RightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGridRow row) row.IsSelected = true;
    }

    private void SyncMap()
    {
        if (_vm.MapTemplate is { } t && _vm.ActiveTileTemplate is { } tiles) MapCanvas.SetMap(t, tiles);
        ApplyMapLayers(MapCanvas);
        if (_minimap is { HasMap: true }) ApplyMapLayers(_minimap.Map);  // the minimap mirrors the main map's layer stack
        if (_guidebook is { IsLoaded: true }) FeedGuidebook();           // the Fishing Guidebook's own map follows the same data
        if (_vm.MapTemplate is { } mt && _vm.ActiveTileTemplate is { } mtiles) MissionCanvas.SetMap(mt, mtiles);
        MissionCanvas.Categories = _vm.MapCategoryLookup;
        MissionCanvas.PlayersListedAt = _vm.PlayersListedAt;
        MissionCanvas.ShowOnline = _vm.MapShowOnline;
        MissionCanvas.Mission = _vm.SelectedMission;
        MissionCanvas.SelectedPhase = _vm.SelectedPhase;
        MissionCanvas.SelectedSpawn = _vm.SelectedSpawn;
        if (Sacc.App.Map.MapDataService.WebpUnsupported) _vm.NoteWebpMissing();
    }

    /// <summary>Translate the view model's top-to-bottom layer stack into bottom-first render layers, resolving
    /// each tile type to its URL and dropping hidden or unavailable layers. Shared by the main map and the minimap.</summary>
    private IReadOnlyList<Map.MapView.MapRenderLayer> BuildBaseLayers()
    {
        if (_vm.MapTemplate is not { } tmpl) return Array.Empty<Map.MapView.MapRenderLayer>();
        string? Url(string id) => tmpl.Types.FirstOrDefault(t => t.Name == id)?.TemplateUrl;

        var list = new List<Map.MapView.MapRenderLayer>();
        for (var i = _vm.MapLayers.Count - 1; i >= 0; i--)   // VM is top-to-bottom; MapView wants bottom-first
        {
            var l = _vm.MapLayers[i];
            if (!l.Visible) continue;
            if (l.IsTemperature) list.Add(new Map.MapView.MapRenderLayer(null, true, l.Opacity));
            else if (Url(l.Id) is { } u) list.Add(new Map.MapView.MapRenderLayer(u, false, l.Opacity));
        }
        return list;
    }

    private void ViewOnScumMap_Click(object sender, RoutedEventArgs e)
    {
        // scum-map.com's own URL format: /en/scum/island/X,Y,zoom (center of view, world coordinates).
        var (x, y) = _vm.MapPoint is { } p ? (p.X, p.Y) : MapCanvas.CenterWorld;
        var zoom = Math.Clamp((int)Math.Round(MapCanvas.Zoom), 0, 8);
        _vm.OpenScumMapCommand.Execute(FormattableString.Invariant($"{x:0.####},{y:0.####},{Math.Max(zoom, 4)}"));
    }

    // A fading banner on the Map for a friend's departure ("… has stopped location sharing" / "… closed the client" /
    // "… timed out"). Stacks a few, holds briefly, then fades and removes itself. Called on the UI thread (share tick).
    private void ShowMapNotice(string text)
    {
        var border = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xC8, 0, 0, 0)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x5F, 0xCB, 0x6B)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(10, 4, 10, 4),
            Margin = new Thickness(0, 0, 0, 4),
            IsHitTestVisible = false,
            Child = new TextBlock { Text = text, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold },
        };
        MapNotices.Children.Add(border);
        while (MapNotices.Children.Count > 4) MapNotices.Children.RemoveAt(0);

        var fade = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(1)) { BeginTime = TimeSpan.FromSeconds(5) };
        fade.Completed += (_, _) => MapNotices.Children.Remove(border);
        border.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    // Chime a shared-locations alert, if the master switch and that category's mute allow it. Each alert maps to a WAV
    // in data\events\ (user-overridable via %LocalAppData%\SACC\events\).
    private void PlayShareAlert(ShareAlert alert)
    {
        if (!_vm.ShouldChime(alert)) return;
        var file = alert switch
        {
            ShareAlert.FriendOnline => "online.wav",
            ShareAlert.FriendOffline => "offline.wav",
            ShareAlert.Imposter => "imposter.wav",
            ShareAlert.Mayday => "mayday.wav",
            ShareAlert.NeedRide => "needride.wav",
            _ => null,
        };
        if (file != null) _eventAudio.Play(file);
    }

    // A watchbox fired: flash the crossing on the map and, unless muted, chime (reusing the online/offline clips —
    // user-overridable in data\events\). Entering uses the arrival tone, leaving the departure tone.
    private void OnWatchboxAlerted(WatchboxAlert alert)
    {
        ShowMapNotice(alert.Message);
        if (_vm.Settings.WatchboxChime)
            _eventAudio.Play(alert.Direction == WatchboxTrigger.Leave ? "offline.wav" : "online.wav");
    }

    // A pattern-of-life break (Phase E3): a player on at an odd hour or far from home. Routed through the same
    // surface as watchboxes — an on-map notice and, unless muted, the arrival chime.
    private void OnPatternBreakAlerted(string message)
    {
        ShowMapNotice(message);
        if (_vm.Settings.WatchboxChime)
            _eventAudio.Play("online.wav");
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Save unsaved kit edits on exit so nothing is lost (the model is autosave now, no leave prompt).
        if (_vm.KitEditorDirty) _vm.SaveAllKits();
        if (_minimap != null)
        {
            _vm.Settings.MinimapLeft = _minimap.Left;
            _vm.Settings.MinimapTop = _minimap.Top;
            _vm.Settings.MinimapSize = _minimap.Width;
        }
        _vm.Save();
        _vm.BroadcastClosedOnExit();   // tell watchers we've closed, if we were broadcasting (best-effort, brief)
        _autoCopy?.Stop();
        _hotkeys?.Dispose();
        _clipboard?.Dispose();
        _minimap?.Close();
        base.OnClosing(e);
    }

    private void MissionTab_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) _vm.ToolSelect = true;
    }

    // ---- Spawner type-ahead: the code box filters the list; Down moves into it, Enter picks or spawns.

    private void ItemCodeBox_PreviewKeyDown(object sender, KeyEventArgs e) =>
        CodeBoxKey(e, ItemMatchesList, () => _vm.SpawnItemCommand.Execute(null));

    private void VehicleCodeBox_PreviewKeyDown(object sender, KeyEventArgs e) =>
        CodeBoxKey(e, VehicleMatchesList, () => _vm.SpawnVehicleCommand.Execute(null));

    private static void CodeBoxKey(KeyEventArgs e, ListBox list, Action spawn)
    {
        if (e.Key == Key.Down && list.Items.Count > 0)
        {
            list.SelectedIndex = 0;
            list.UpdateLayout();
            (list.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem)?.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            spawn();
            e.Handled = true;
        }
    }

    // Items list: a single click only selects the row (it no longer fills the code box, which would filter the
    // list down to that one code); double-click or Enter adds the item to the "To spawn" basket with the current
    // amount and stack settings. Vehicles keep the pick-into-box behavior.
    private void VehicleMatches_Click(object sender, MouseButtonEventArgs e) => PickFrom(VehicleMatchesList, c => _vm.VehicleCode = c, VehicleCodeBox, focus: false);

    private void ItemMatches_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemMatchesList.SelectedItem is string code) _vm.AddToSpawnQueueCommand.Execute(code);
    }

    private void VehicleMatches_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (VehicleMatchesList.SelectedItem is string code) _vm.SpawnVehicleCommand.Execute(code);
    }

    private void ItemMatches_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ItemMatchesList.SelectedItem is string code) { _vm.AddToSpawnQueueCommand.Execute(code); e.Handled = true; }
    }

    private void VehicleMatches_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { PickFrom(VehicleMatchesList, c => _vm.VehicleCode = c, VehicleCodeBox, focus: true); e.Handled = true; }
    }

    private static void PickFrom(ListBox list, Action<string> set, TextBox box, bool focus)
    {
        if (list.SelectedItem is not string code) return;
        set(code);
        if (!focus) return;
        box.Focus();
        box.CaretIndex = box.Text.Length;
    }

    private void KitOption_Click(object sender, RoutedEventArgs e) => _vm.MarkKitDirty();

    private bool _suppressKitScroll;

    // Remember a kit folder group's collapsed state so it survives the list's refreshes.
    private void KitFolder_Expanded(object sender, RoutedEventArgs e) => UpdateKitFolderCollapsed(sender, false);
    private void KitFolder_Collapsed(object sender, RoutedEventArgs e) => UpdateKitFolderCollapsed(sender, true);

    private void UpdateKitFolderCollapsed(object sender, bool collapsed)
    {
        if ((sender as FrameworkElement)?.DataContext is System.Windows.Data.CollectionViewGroup group)
        {
            _vm.SetKitFolderCollapsed(group.Name as string ?? "", collapsed);
        }
    }

    private void KitList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // During a scroll-preserving refresh, don't scroll the selected kit into view — that would nudge the view.
        if (_suppressKitScroll) return;
        if (KitList.SelectedItem != null) KitList.ScrollIntoView(KitList.SelectedItem);
    }

    // Refresh the kit list (to re-sort/re-group after an edit) without the view jumping: remember the scroll offset,
    // refresh, force the re-layout now and restore the offset, then re-assert it after any late layout, keeping
    // SelectionChanged from re-scrolling meanwhile. (The kit list is non-virtualized so its height stays constant,
    // which is what lets the restore actually hold.)
    private void RefreshKitListKeepingScroll()
    {
        var scroll = FindScrollViewer(KitList);
        if (scroll is null) { _vm.KitsView.Refresh(); return; }

        var offset = scroll.VerticalOffset;
        _suppressKitScroll = true;
        _vm.KitsView.Refresh();
        KitList.UpdateLayout();                    // settle the re-measure now so the offset maps correctly
        scroll.ScrollToVerticalOffset(offset);
        Dispatcher.BeginInvoke(new Action(() =>
        {
            scroll.ScrollToVerticalOffset(offset); // catch anything that nudged it after this pass
            _suppressKitScroll = false;
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    // ---- drag kit items from the open kit onto another kit in the list, to move them there.
    private Point _kitDragStart;
    private List<KitItem>? _kitDragItems;
    // When a press lands on an already-multi-selected row we suppress the grid's mouse-down (which would collapse the
    // selection to that one row); if the gesture turns out to be a plain click, not a drag, we collapse to it on mouse-up.
    private KitItem? _kitDragPendingRow;

    private void KitItemsGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _kitDragStart = e.GetPosition(null);
        _kitDragItems = null;
        _kitDragPendingRow = null;
        // Let Ctrl/Shift clicks build the multi-selection — don't arm a drag that a stray move would hijack.
        if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0) return;
        // Preview runs before the grid updates selection, so SelectedItems is still the multi-selection the drag means.
        if (RowItemUnder(e.OriginalSource as DependencyObject) is not { } clicked) return;
        var selected = KitItemsGrid.SelectedItems.Cast<KitItem>().ToList();
        if (selected.Count > 1 && selected.Contains(clicked))
        {
            // Dragging an existing batch: keep the whole selection, and stop the grid from collapsing it on mouse-down.
            _kitDragItems = selected;
            _kitDragPendingRow = clicked;
            e.Handled = true;
        }
        else
        {
            // A single row (or one outside the selection): let the grid select/edit as usual; still allow dragging it.
            _kitDragItems = [clicked];
        }
    }

    private void KitItemsGrid_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _kitDragItems is not { Count: > 0 } items) return;
        var p = e.GetPosition(null);
        if (Math.Abs(p.X - _kitDragStart.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(p.Y - _kitDragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _kitDragItems = null;
        _kitDragPendingRow = null;   // it's a drag, not a click — don't collapse the selection on mouse-up
        // Commit any in-progress cell edit first: a view Refresh during the move throws "not allowed during EditItem".
        try { KitItemsGrid.CommitEdit(DataGridEditingUnit.Row, true); } catch { /* nothing to commit */ }
        // WPF raises no wheel events during a drag, and the OLE drag loop doesn't surface them to WPF's dispatcher, so
        // install a low-level mouse hook for the duration to let the wheel scroll the kit list (reaching off-screen kits).
        InstallDragWheelHook();
        try
        {
            DragDrop.DoDragDrop(KitItemsGrid, new DataObject(typeof(List<KitItem>), items), DragDropEffects.Move | DragDropEffects.Copy);
        }
        finally
        {
            RemoveDragWheelHook();
        }
    }

    // ---- low-level mouse-wheel hook, active only during a kit-item drag, to scroll the kit list under the cursor.
    private const int WH_MOUSE_LL = 14;
    private const int WM_MOUSEWHEEL = 0x020A;
    private IntPtr _dragWheelHook = IntPtr.Zero;
    private LowLevelMouseProc? _dragWheelProc;

    private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct MsllHookStruct { public int X; public int Y; public uint MouseData; public uint Flags; public uint Time; public IntPtr ExtraInfo; }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookExW(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? lpModuleName);

    private void InstallDragWheelHook()
    {
        _dragWheelProc = DragWheelHookCallback;   // keep the delegate alive for the hook's lifetime
        _dragWheelHook = SetWindowsHookExW(WH_MOUSE_LL, _dragWheelProc, GetModuleHandleW(null), 0);
    }

    private void RemoveDragWheelHook()
    {
        if (_dragWheelHook != IntPtr.Zero) { UnhookWindowsHookEx(_dragWheelHook); _dragWheelHook = IntPtr.Zero; }
        _dragWheelProc = null;
    }

    private IntPtr DragWheelHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && (int)wParam == WM_MOUSEWHEEL)
        {
            var data = System.Runtime.InteropServices.Marshal.PtrToStructure<MsllHookStruct>(lParam);
            var delta = (short)((data.MouseData >> 16) & 0xFFFF);
            if (delta != 0)
            {
                try
                {
                    var local = KitList.PointFromScreen(new Point(data.X, data.Y));
                    if (local.X >= 0 && local.Y >= 0 && local.X <= KitList.ActualWidth && local.Y <= KitList.ActualHeight
                        && FindScrollViewer(KitList) is { } scroll)
                    {
                        for (var i = 0; i < 3; i++) { if (delta > 0) scroll.LineUp(); else scroll.LineDown(); }
                        return (IntPtr)1;   // handled: don't pass the wheel on
                    }
                }
                catch { /* ignore transient layout issues during the drag */ }
            }
        }

        return CallNextHookEx(_dragWheelHook, nCode, wParam, lParam);
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        if (root is ScrollViewer sv) return sv;
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            if (FindScrollViewer(System.Windows.Media.VisualTreeHelper.GetChild(root, i)) is { } found) return found;
        }

        return null;
    }

    private void KitItemsGrid_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        // A press on a multi-selection that never became a drag: now it's a plain click, so collapse to that row.
        if (_kitDragPendingRow is { } row)
        {
            KitItemsGrid.SelectedItems.Clear();
            KitItemsGrid.SelectedItem = row;
        }

        _kitDragItems = null;
        _kitDragPendingRow = null;
    }

    private void KitList_DragOver(object sender, DragEventArgs e)
    {
        var target = KitUnder(e.OriginalSource as DependencyObject);
        var ok = e.Data.GetDataPresent(typeof(List<KitItem>)) && target != null && !ReferenceEquals(target, _vm.SelectedKit);
        e.Effects = ok ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void KitList_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(List<KitItem>)) is not List<KitItem> { Count: > 0 } items) return;
        if (KitUnder(e.OriginalSource as DependencyObject) is not { } target || ReferenceEquals(target, _vm.SelectedKit)) return;

        // The copy/move choice lives in two places: the panel checkbox sets the default, and the drop prompt shows it
        // pre-ticked so you can change it for this drop. The prompt's checkbox is the final say, and the panel follows it.
        var (choice, move) = ChoiceDialog.Ask(this,
            $"Drop {items.Count} item(s) onto kit '{target.Label}'.",
            "Move them (remove from this kit) — otherwise they're copied", MoveItemsCheck.IsChecked == true,
            "Ignore Duplicates", "Add All", "Just Remove", "Cancel");
        KitMoveMode? mode = choice switch
        {
            "Ignore Duplicates" => KitMoveMode.IgnoreDuplicates,
            "Add All" => KitMoveMode.AddAll,
            "Just Remove" => KitMoveMode.JustRemove,
            _ => null,
        };
        if (mode is { } m)
        {
            MoveItemsCheck.IsChecked = move;   // keep the panel checkbox in step with what was chosen on the prompt
            // Just Remove always takes rows out of the source; for the other actions, the checkbox decides copy vs move.
            _vm.MoveKitItems(target, items, m, copy: m != KitMoveMode.JustRemove && !move);
        }
    }

    private static KitItem? RowItemUnder(DependencyObject? node)
    {
        for (var n = node; n != null; n = System.Windows.Media.VisualTreeHelper.GetParent(n))
            if (n is DataGridRow row)
            {
                return row.Item as KitItem;
            }

        return null;
    }

    private static Kit? KitUnder(DependencyObject? node)
    {
        for (var n = node; n != null; n = System.Windows.Media.VisualTreeHelper.GetParent(n))
            if (n is ListBoxItem item)
            {
                return item.DataContext as Kit;
            }

        return null;
    }

    // Ask what to do with a kit's unsaved edits: Yes = save, No = discard, Cancel = stay.
    private SaveChoice AskSaveKit(string msg) => MessageBox.Show(this, msg, "SACC",
        MessageBoxButton.YesNoCancel, MessageBoxImage.Warning) switch
    {
        MessageBoxResult.Yes => SaveChoice.Save,
        MessageBoxResult.No => SaveChoice.Discard,
        _ => SaveChoice.Cancel,
    };

    // Kit name edits are metadata: commit the text, then save the name/folder immediately (not via the item "unsaved" flow).
    private void KitDetail_LostFocus(object sender, RoutedEventArgs e)
    {
        KitNameBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        _vm.SaveKitNameAndFolder();
    }

    // ---- Kit add-item row: Down enters the suggestions, Enter picks (in the list) or adds (in the box).

    private void NewItemBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down when _vm.NewItemPopupOpen && NewItemSuggestions.Items.Count > 0:
                NewItemSuggestions.SelectedIndex = 0;
                NewItemSuggestions.UpdateLayout();
                (NewItemSuggestions.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem)?.Focus();
                e.Handled = true;
                break;
            case Key.Escape when _vm.NewItemPopupOpen:
                _vm.NewItemPopupOpen = false;
                e.Handled = true; // don't let Esc also trigger Stop
                break;
            case Key.Enter:
                // With suggestions showing and nothing exact typed yet, Enter takes the top suggestion first.
                if (_vm.NewItemPopupOpen && _vm.NewItemMatches.Count > 0) _vm.PickNewItem(_vm.NewItemMatches[0]);
                else if (_vm.AddKitItemCommand.CanExecute(null)) _vm.AddKitItemCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    private void NewItemField_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (_vm.AddKitItemCommand.CanExecute(null)) _vm.AddKitItemCommand.Execute(null);
        NewItemBox.Focus();
        e.Handled = true;
    }

    private void NewItemSuggestions_Click(object sender, MouseButtonEventArgs e) => PickSuggestion();

    private void NewItemSuggestions_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { PickSuggestion(); e.Handled = true; }
        else if (e.Key == Key.Escape) { _vm.NewItemPopupOpen = false; NewItemBox.Focus(); e.Handled = true; }
    }

    private void PickSuggestion()
    {
        if (NewItemSuggestions.SelectedItem is not string code) return;
        _vm.PickNewItem(code);
        NewItemBox.Focus();
        NewItemBox.CaretIndex = NewItemBox.Text.Length;
    }

    // ---- Container builder autocomplete: the code box and the contents box both suggest from the item list.

    private static void FocusFirstSuggestion(ListBox list)
    {
        list.SelectedIndex = 0;
        list.UpdateLayout();
        (list.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem)?.Focus();
    }

    private void ContainerCodeBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down when _vm.ContainerCodePopupOpen && ContainerCodeSuggestions.Items.Count > 0:
                FocusFirstSuggestion(ContainerCodeSuggestions); e.Handled = true; break;
            case Key.Escape when _vm.ContainerCodePopupOpen:
                _vm.ContainerCodePopupOpen = false; e.Handled = true; break;
            case Key.Enter when _vm.ContainerCodePopupOpen && _vm.ContainerCodeMatches.Count > 0:
                _vm.PickContainerCode(_vm.ContainerCodeMatches[0]); e.Handled = true; break;
        }
    }

    private void ContainerCodeSuggestions_Click(object sender, MouseButtonEventArgs e) => PickContainerCodeSuggestion();

    private void ContainerCodeSuggestions_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { PickContainerCodeSuggestion(); e.Handled = true; }
        else if (e.Key == Key.Escape) { _vm.ContainerCodePopupOpen = false; ContainerCodeBox.Focus(); e.Handled = true; }
    }

    private void PickContainerCodeSuggestion()
    {
        if (ContainerCodeSuggestions.SelectedItem is not string code) return;
        _vm.PickContainerCode(code);
        ContainerCodeBox.Focus();
        ContainerCodeBox.CaretIndex = ContainerCodeBox.Text.Length;
    }

    private void ContainerItemBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down when _vm.ContainerItemPopupOpen && ContainerItemSuggestions.Items.Count > 0:
                FocusFirstSuggestion(ContainerItemSuggestions); e.Handled = true; break;
            case Key.Escape when _vm.ContainerItemPopupOpen:
                _vm.ContainerItemPopupOpen = false; e.Handled = true; break;
            case Key.Enter:
                if (_vm.ContainerItemPopupOpen && _vm.ContainerItemMatches.Count > 0) _vm.PickContainerItem(_vm.ContainerItemMatches[0]);
                else if (_vm.AddContainerItemCommand.CanExecute(null)) _vm.AddContainerItemCommand.Execute(null);
                e.Handled = true; break;
        }
    }

    private void ContainerItemSuggestions_Click(object sender, MouseButtonEventArgs e) => PickContainerItemSuggestion();

    private void ContainerItemSuggestions_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { PickContainerItemSuggestion(); e.Handled = true; }
        else if (e.Key == Key.Escape) { _vm.ContainerItemPopupOpen = false; ContainerItemBox.Focus(); e.Handled = true; }
    }

    private void PickContainerItemSuggestion()
    {
        if (ContainerItemSuggestions.SelectedItem is not string code) return;
        _vm.PickContainerItem(code);
        ContainerItemBox.Focus();
        ContainerItemBox.CaretIndex = ContainerItemBox.Text.Length;
    }

    private void ContainerPresets_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBox { SelectedItem: Sacc.Core.Model.ContainerPreset p }) _vm.SpawnContainerPresetCommand.Execute(p);
    }

    // ---- drag to reorder the saved-containers list

    private Point _presetDragStart;
    private Sacc.Core.Model.ContainerPreset? _presetDragItem;

    private void ContainerPresets_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _presetDragStart = e.GetPosition(null);
        // A press on the ✕ remove button must not arm a drag.
        _presetDragItem = IsWithinButton(e.OriginalSource as DependencyObject) ? null : PresetUnder(e.OriginalSource as DependencyObject);
    }

    private void ContainerPresets_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _presetDragItem is not { } item) return;
        var p = e.GetPosition(null);
        if (Math.Abs(p.X - _presetDragStart.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(p.Y - _presetDragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var dragged = item;
        _presetDragItem = null;
        DragDrop.DoDragDrop(ContainerPresetsList, new DataObject(typeof(Sacc.Core.Model.ContainerPreset), dragged), DragDropEffects.Move);
    }

    private void ContainerPresets_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(Sacc.Core.Model.ContainerPreset)) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void ContainerPresets_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(Sacc.Core.Model.ContainerPreset)) is not Sacc.Core.Model.ContainerPreset dragged) return;
        _vm.MoveContainerPreset(dragged, PresetUnder(e.OriginalSource as DependencyObject));
    }

    private static Sacc.Core.Model.ContainerPreset? PresetUnder(DependencyObject? node)
    {
        for (var n = node; n != null; n = System.Windows.Media.VisualTreeHelper.GetParent(n))
            if (n is ListBoxItem item) return item.DataContext as Sacc.Core.Model.ContainerPreset;
        return null;
    }

    private static bool IsWithinButton(DependencyObject? node)
    {
        for (var n = node; n != null; n = System.Windows.Media.VisualTreeHelper.GetParent(n))
            if (n is System.Windows.Controls.Primitives.ButtonBase) return true;
        return false;
    }

    private void Bookmarks_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e) =>
        Dispatcher.BeginInvoke(new Action(_vm.Save));

    // Bookmarks are plain objects, so the Sector column only recomputes after an edited X/Y row is committed.
    private void BookmarksGrid_RowEditEnding(object sender, DataGridRowEditEndingEventArgs e) =>
        Dispatcher.BeginInvoke(new Action(() => BookmarksGrid.Items.Refresh()), System.Windows.Threading.DispatcherPriority.Background);

    // Delete the whole selection (Ctrl/Shift multi-select) after a confirm.
    private void BookmarksDelete_Click(object sender, RoutedEventArgs e) => _vm.DeleteBookmarks(BookmarksGrid.SelectedItems);

    private void BookmarksGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Only when a row/cell has focus — not while typing into a cell's editor.
        if (e.Key == Key.Delete && e.OriginalSource is DataGridCell or DataGridRow && BookmarksGrid.SelectedItems.Count > 0)
        {
            _vm.DeleteBookmarks(BookmarksGrid.SelectedItems);
            e.Handled = true;
        }
    }

    // Kit item cell edits are held in memory until the user saves the kit.
    private void KitItems_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e) =>
        Dispatcher.BeginInvoke(new Action(_vm.MarkKitDirty));

    // Row add/delete changes the item count shown in the kit list, so refresh it (and mark the kit dirty).
    private void KitItems_RowEditEnding(object sender, DataGridRowEditEndingEventArgs e) =>
        Dispatcher.BeginInvoke(new Action(_vm.KitItemsChanged));

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        base.OnPreviewKeyUp(e);
        // A built-in row delete in the kit items grid: refresh the list count and mark the kit dirty.
        // Scope to that grid so deletes in other grids (e.g. Locations) don't touch kit state.
        if (e.Key == Key.Delete && e.OriginalSource is DependencyObject src
            && (src is DataGridCell or DataGridRow) && OwnedBy(src, KitItemsGrid))
            _vm.KitItemsChanged();
    }

    private static bool OwnedBy(DependencyObject node, DependencyObject ancestor)
    {
        for (var n = node; n != null; n = System.Windows.Media.VisualTreeHelper.GetParent(n))
            if (ReferenceEquals(n, ancestor)) return true;
        return false;
    }
}
