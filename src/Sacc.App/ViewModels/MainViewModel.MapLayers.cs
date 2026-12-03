using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using Sacc.App.Infrastructure;
using Sacc.Core;

namespace Sacc.App.ViewModels;

/// <summary>The Map tab's base-map layer stack: tile types (Regular, Tactical, …) plus the temperature
/// overlay, each toggled, reordered and faded independently and stacked over one another.</summary>
public sealed partial class MainViewModel
{
    /// <summary>The stack, top-to-bottom (index 0 draws on top). Bound by the Map tab's layer list.</summary>
    public ObservableCollection<MapLayerVM> MapLayers { get; } = new();

    /// <summary>The map overlays as one uniform list (visibility + opacity for the area overlays), the Phase-B
    /// generalization of the scattered Show* toggles. Order is fixed in this slice; each row's visibility rides
    /// the existing MapShow* flags so persistence is unchanged, and opacity is stored in Settings.MapOverlayOpacity.</summary>
    public ObservableCollection<MapOverlayVM> MapOverlayLayers { get; } = new();

    public ICommand MoveMapLayerUpCommand { get; private set; } = null!;
    public ICommand MoveMapLayerDownCommand { get; private set; } = null!;

    private void InitMapLayers()
    {
        MoveMapLayerUpCommand = new RelayCommand(
            p => MoveMapLayer(p, -1), p => p is MapLayerVM vm && MapLayers.IndexOf(vm) > 0);
        MoveMapLayerDownCommand = new RelayCommand(
            p => MoveMapLayer(p, +1), p => p is MapLayerVM vm && MapLayers.IndexOf(vm) >= 0 && MapLayers.IndexOf(vm) < MapLayers.Count - 1);
        InitOverlayLayers();
    }

    /// <summary>Build the unified overlay rows once. Each row binds straight to an existing MapShow* flag for
    /// visibility; the area overlays also carry an opacity id into <see cref="Settings"/>.MapOverlayOpacity.</summary>
    private void InitOverlayLayers()
    {
        MapOverlayLayers.Clear();
        void Add(string name, Func<bool> get, Action<bool> set, string prop, string? opacityId = null, string? tip = null) =>
            MapOverlayLayers.Add(new MapOverlayVM(name, get, set, opacityId, OverlayOpacity, SetOverlayOpacity, this, prop, tip));

        // Flags, vehicles and tracks come from admin #List reads, so they're admin-edition only (as before).
        if (!AppPaths.IsPlayerEdition)
        {
            Add("Base flags", () => MapShowFlags, v => MapShowFlags = v, nameof(MapShowFlags),
                tip: "Base claim flags from #ListFlags. Fetch them with Refresh / Paste below.");
            Add("Vehicles", () => MapShowVehicles, v => MapShowVehicles = v, nameof(MapShowVehicles),
                tip: "Spawned vehicles from #ListSpawnedVehicles. Fetch them with Refresh / Paste below.");
            Add("Player tracks", () => MapShowTracks, v => MapShowTracks = v, nameof(MapShowTracks), "tracks",
                "Where tracked players went: a ring where a run starts, a dot where it ends. Set up tracking below.");
        }
        Add("Saved locations", () => MapShowBookmarks, v => MapShowBookmarks = v, nameof(MapShowBookmarks),
            tip: "Your own saved map locations (bookmarks).");
        Add("Threat zones", () => MapShowThreatZones, v => MapShowThreatZones = v, nameof(MapShowThreatZones), "threat",
            "The island's threat zones, where hordes spawn: red = high (HTZ), amber = medium (MTZ). Bundled with SACC.");
        Add("Hunting areas", () => MapShowHuntingAreas, v => MapShowHuntingAreas = v, nameof(MapShowHuntingAreas), "hunting",
            "The island's hunting areas, where animals live (brown); purple = a mutant den. Bundled with SACC.");
        Add("Patrol paths", () => MapShowPatrolPaths, v => MapShowPatrolPaths = v, nameof(MapShowPatrolPaths), "patrol",
            "The routes the sentry mechs walk at military locations (orange dashed line, a dot at each spawner).");
        Add("Island place names", () => MapShowLocations, v => MapShowLocations = v, nameof(MapShowLocations), "locations",
            "The island's place names (towns and POIs) at their centres; names show as you zoom in.");
        Add("Water (rivers & lakes)", () => MapShowWater, v => MapShowWater = v, nameof(MapShowWater), "water",
            "The island's water: the saltwater sea from the terrain grid plus freshwater rivers and lakes.");
    }

    /// <summary>An overlay's stored opacity (clamped), 1.0 when it has never been faded.</summary>
    public double OverlayOpacity(string id) =>
        Sacc.Core.MapLayers.ClampOpacity(Settings.MapOverlayOpacity.TryGetValue(id, out var v) ? v : 1.0);

    private void SetOverlayOpacity(string id, double value)
    {
        Settings.MapOverlayOpacity[id] = Sacc.Core.MapLayers.ClampOpacity(value);
        Save();
        MapChanged?.Invoke();
    }

    /// <summary>Reconcile the saved stack with the types the loaded map offers, then rebuild the bound list.
    /// Safe to call whenever the map (re)loads or its type list changes.</summary>
    public void RebuildMapLayers()
    {
        var reconciled = Sacc.Core.MapLayers.Reconcile(
            Settings.MapLayers, MapTypeNames, Settings.MapType, Settings.MapShowTemperature);
        Settings.MapLayers = reconciled;

        MapLayers.Clear();
        foreach (var state in reconciled)
        {
            var isTemp = state.Id == Sacc.Core.MapLayers.TemperatureId;
            var name = isTemp ? "Temperature (est.)" : state.Id;
            MapLayers.Add(new MapLayerVM(state, name, isTemp, OnMapLayerChanged));
        }
        Raise(nameof(MapLayers));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>A layer's visibility, opacity or order changed: mirror the derived single-layer settings the
    /// minimap and mission preview still read, persist, and redraw.</summary>
    private void OnMapLayerChanged()
    {
        // Keep MapType pointing at the top visible tile layer, so the minimap/mission fallbacks stay sensible.
        var topBase = MapLayers.FirstOrDefault(l => l is { IsTemperature: false, Visible: true });
        if (topBase != null && Settings.MapType != topBase.Id) { Settings.MapType = topBase.Id; Raise(nameof(MapType)); }

        var temp = MapLayers.FirstOrDefault(l => l.IsTemperature);
        if (temp != null && Settings.MapShowTemperature != temp.Visible)
        {
            Settings.MapShowTemperature = temp.Visible;
            Raise(nameof(MapShowTemperature));
        }

        Save();
        MapChanged?.Invoke();
    }

    private void MoveMapLayer(object? param, int dir)
    {
        if (param is not MapLayerVM vm) return;
        var i = MapLayers.IndexOf(vm);
        var j = i + dir;
        if (i < 0 || j < 0 || j >= MapLayers.Count) return;

        MapLayers.Move(i, j);
        var s = Settings.MapLayers;                 // same order as the bound list; keep them in lockstep
        (s[i], s[j]) = (s[j], s[i]);
        OnMapLayerChanged();
        CommandManager.InvalidateRequerySuggested();
    }
}

/// <summary>Binds one <see cref="MapLayerState"/> for the Map tab's layer list; edits write through to the
/// persisted state and call back to redraw/save.</summary>
public sealed class MapLayerVM : ObservableObject
{
    private readonly MapLayerState _state;
    private readonly Action _changed;

    public MapLayerVM(MapLayerState state, string displayName, bool isTemperature, Action changed)
    {
        _state = state;
        DisplayName = displayName;
        IsTemperature = isTemperature;
        _changed = changed;
    }

    public string Id => _state.Id;
    public string DisplayName { get; }
    public bool IsTemperature { get; }

    public bool Visible
    {
        get => _state.Visible;
        set { if (_state.Visible == value) return; _state.Visible = value; Raise(); _changed(); }
    }

    public double Opacity
    {
        get => _state.Opacity;
        set
        {
            var v = Sacc.Core.MapLayers.ClampOpacity(value);
            if (_state.Opacity == v) return;
            _state.Opacity = v;
            Raise();
            Raise(nameof(OpacityPercent));
            _changed();
        }
    }

    public int OpacityPercent => (int)Math.Round(Opacity * 100);
}

/// <summary>One row in the unified Overlays list. Visibility reads/writes an existing MapShow* flag (so it
/// persists and redraws through the paths that already exist), and re-raises when that flag changes elsewhere
/// (e.g. a flags refresh turns the layer on). Opacity, when the overlay supports it, is stored by id in
/// Settings.MapOverlayOpacity; marker overlays leave it null and show no slider.</summary>
public sealed class MapOverlayVM : ObservableObject
{
    private readonly Func<bool> _getVisible;
    private readonly Action<bool> _setVisible;
    private readonly string? _opacityId;
    private readonly Func<string, double> _getOpacity;
    private readonly Action<string, double> _setOpacity;

    public MapOverlayVM(
        string displayName, Func<bool> getVisible, Action<bool> setVisible,
        string? opacityId, Func<string, double> getOpacity, Action<string, double> setOpacity,
        INotifyPropertyChanged owner, string sourceProperty, string? tip = null)
    {
        DisplayName = displayName;
        Tip = tip;
        _getVisible = getVisible;
        _setVisible = setVisible;
        _opacityId = opacityId;
        _getOpacity = getOpacity;
        _setOpacity = setOpacity;
        // Keep the row in step when the underlying flag is toggled from somewhere else.
        owner.PropertyChanged += (_, e) => { if (e.PropertyName == sourceProperty) Raise(nameof(Visible)); };
    }

    public string DisplayName { get; }
    public string? Tip { get; }
    public bool HasOpacity => _opacityId != null;

    public bool Visible
    {
        get => _getVisible();
        set { if (_getVisible() == value) return; _setVisible(value); Raise(); }
    }

    public double Opacity
    {
        get => _opacityId == null ? 1.0 : _getOpacity(_opacityId);
        set
        {
            if (_opacityId == null) return;
            var v = Sacc.Core.MapLayers.ClampOpacity(value);
            if (_getOpacity(_opacityId) == v) return;
            _setOpacity(_opacityId, v);
            Raise();
            Raise(nameof(OpacityPercent));
        }
    }

    public int OpacityPercent => (int)Math.Round(Opacity * 100);
}
