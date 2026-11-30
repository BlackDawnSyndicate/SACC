using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using Sacc.App.Infrastructure;
using Sacc.App.Map;
using Sacc.Core;

namespace Sacc.App.ViewModels;

/// <summary>
/// The Map tab's hand-editable water layer: load the traced overlay (<see cref="AppPaths.ActiveWaterOverlay"/>), let the
/// user drag/add/delete vertices and draw new shapes on the map (<see cref="MapView"/>), and save their edits to their
/// own <see cref="AppPaths.UserWaterOverlay"/> copy so the bundled seed stays pristine. The overlay supersedes the mined
/// water once loaded. Edits land as GeoJSON — the format a future "draw your own paths and polygons" add-on will share.
/// </summary>
public sealed partial class MainViewModel
{
    private WaterOverlay? _waterLayer;
    private bool _waterLayerTried;

    // Undo history: a snapshot of the overlay is banked after every committed edit, so Ctrl+Z (or the Undo
    // button) can roll the whole overlay back a step. _waterBaseline mirrors the last committed state.
    private readonly Stack<WaterOverlay> _waterUndo = new();
    private readonly Stack<WaterOverlay> _waterRedo = new();
    private WaterOverlay? _waterBaseline;
    private const int WaterUndoCap = 40;

    /// <summary>Dev-only: whether the hand-editable Water tab shows. Players get the finalized water read-only;
    /// editing the source data is gated behind the SACC_DEV env var (<see cref="AppPaths.DevMode"/>).</summary>
    public bool IsDevMode => AppPaths.DevMode;

    /// <summary>The editable water overlay (lazy: the bundled seed, or the user's edited copy if present).</summary>
    public WaterOverlay? WaterLayer
    {
        get { EnsureWaterLayer(); return _waterLayer; }
    }

    /// <summary>The overlay's features, wrapped for the editor list (type, name, delete). Rebuilt on add/remove.</summary>
    public ObservableCollection<WaterFeatureVM> WaterFeatures { get; } = new();

    private void EnsureWaterLayer()
    {
        if (_waterLayerTried) return;
        _waterLayerTried = true;
        try
        {
            if (File.Exists(AppPaths.ActiveWaterOverlay)) _waterLayer = WaterOverlay.Load(AppPaths.ActiveWaterOverlay);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            FileLog.Write("WARN", $"Water overlay unreadable: {ex.Message}");
        }

        _waterLayer ??= WaterOverlay.Empty();
        RebuildWaterList();
        _waterBaseline = CloneOverlay(_waterLayer);
    }

    private bool _waterEditMode;
    /// <summary>Turns the map's water-editing handles on; also forces the water layer visible.</summary>
    public bool MapWaterEditMode
    {
        get => _waterEditMode;
        set
        {
            if (!Set(ref _waterEditMode, value)) return;
            if (value) { EnsureWaterLayer(); MapShowWater = true; }
            else MapWaterDrawMode = MapView.WaterDrawMode.None;
            Raise(nameof(WaterEditHint));
            WaterEditPush?.Invoke();
        }
    }

    private MapView.WaterDrawMode _drawMode;
    /// <summary>Which new shape (if any) is being traced by clicking the map.</summary>
    public MapView.WaterDrawMode MapWaterDrawMode
    {
        get => _drawMode;
        set
        {
            if (!Set(ref _drawMode, value)) return;
            Raise(nameof(IsDrawingArea));
            Raise(nameof(IsDrawingPath));
            Raise(nameof(WaterEditHint));
            WaterEditPush?.Invoke();
        }
    }

    public bool IsDrawingArea => _drawMode == MapView.WaterDrawMode.Area;
    public bool IsDrawingPath => _drawMode == MapView.WaterDrawMode.Path;

    /// <summary>What the editor can do right now, shown under the controls.</summary>
    public string WaterEditHint => _drawMode switch
    {
        MapView.WaterDrawMode.Area => "Click to place the outline; double-click or Enter to close it, Esc to cancel, Backspace to undo a point.",
        MapView.WaterDrawMode.Path => "Click to lay the path; double-click or Enter to finish, Esc to cancel, Backspace to undo a point.",
        _ when _waterEditMode => "Click a shape to select it. Drag a vertex to move it, a midpoint dot to add one, right-click a vertex to delete it. Drag the shape to move it whole; Delete removes it. Ctrl+Z undoes.",
        _ => "Turn on Edit water to reshape the water by hand.",
    };

    public string WaterFeaturesLabel => $"Shapes ({WaterFeatures.Count})";

    /// <summary>Push edit-mode / draw-mode / overlay onto the map canvas (set up in MainWindow).</summary>
    public event Action? WaterEditPush;
    /// <summary>Push the selected feature onto the map canvas (list → map).</summary>
    public event Action<WaterFeature?>? WaterSelectPush;

    private WaterFeatureVM? _selectedWaterFeature;
    public WaterFeatureVM? SelectedWaterFeature
    {
        get => _selectedWaterFeature;
        set { if (Set(ref _selectedWaterFeature, value)) WaterSelectPush?.Invoke(value?.Model); }
    }

    private ICommand? _newArea, _newPath, _deleteWater, _resetWater, _undoWater, _redoWater;

    public ICommand UndoWaterCommand => _undoWater ??= new RelayCommand(UndoWater, () => _waterUndo.Count > 0);
    public ICommand RedoWaterCommand => _redoWater ??= new RelayCommand(RedoWater, () => _waterRedo.Count > 0);

    public ICommand NewWaterAreaCommand => _newArea ??= new RelayCommand(() =>
    {
        MapWaterEditMode = true;
        MapWaterDrawMode = IsDrawingArea ? MapView.WaterDrawMode.None : MapView.WaterDrawMode.Area;
    });

    public ICommand NewWaterPathCommand => _newPath ??= new RelayCommand(() =>
    {
        MapWaterEditMode = true;
        MapWaterDrawMode = IsDrawingPath ? MapView.WaterDrawMode.None : MapView.WaterDrawMode.Path;
    });

    public ICommand DeleteWaterFeatureCommand => _deleteWater ??= new RelayCommand(p =>
    {
        var vm = (p as WaterFeatureVM) ?? _selectedWaterFeature;
        if (vm == null || _waterLayer == null) return;
        _waterLayer.Features.Remove(vm.Model);
        SelectedWaterFeature = null;
        WaterSelectPush?.Invoke(null);
        CommitWater();
    }, p => (p as WaterFeatureVM ?? _selectedWaterFeature) != null);

    /// <summary>Reload the traced seed, discarding hand edits (deletes the user's water-overlay.geojson copy).</summary>
    public ICommand ResetWaterSeedCommand => _resetWater ??= new RelayCommand(() =>
    {
        try
        {
            if (File.Exists(AppPaths.UserWaterOverlay)) File.Delete(AppPaths.UserWaterOverlay);
            _waterLayer = File.Exists(AppPaths.BundledWaterOverlay) ? WaterOverlay.Load(AppPaths.BundledWaterOverlay) : WaterOverlay.Empty();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            Status = $"Couldn't reset the water overlay: {ex.Message}";
            return;
        }

        SelectedWaterFeature = null;
        WaterSelectPush?.Invoke(null);
        RebuildWaterList();
        _waterBaseline = _waterLayer == null ? null : CloneOverlay(_waterLayer);
        _waterUndo.Clear();
        _waterRedo.Clear();
        WaterEditPush?.Invoke();   // hand the canvas the fresh overlay instance
        CommandManager.InvalidateRequerySuggested();
        Status = "Water overlay reset to the traced seed.";
    });

    /// <summary>Called by the map after a vertex/shape edit: bank it for undo, save, and refresh the list if the count changed.</summary>
    public void WaterEdited() => CommitWater();

    /// <summary>Bank the overlay's pre-edit state for undo, drop any redo branch, then save (and refresh the list when a
    /// shape was added or removed). Every edit that persists — map vertex/shape edits, list delete, salt/fresh retype —
    /// funnels through here, so undo covers them all.</summary>
    private void CommitWater()
    {
        if (_waterLayer == null) return;

        if (_waterBaseline != null)
        {
            _waterUndo.Push(_waterBaseline);
            if (_waterUndo.Count > WaterUndoCap)
            {
                var newest = _waterUndo.Take(WaterUndoCap).ToList();   // Stack enumerates newest-first
                _waterUndo.Clear();
                for (var i = newest.Count - 1; i >= 0; i--) _waterUndo.Push(newest[i]);
            }
        }

        _waterRedo.Clear();
        _waterBaseline = CloneOverlay(_waterLayer);

        if (_waterLayer.Features.Count != WaterFeatures.Count) RebuildWaterList();
        SaveWaterOverlay();
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Roll the overlay back one committed edit.</summary>
    public void UndoWater()
    {
        if (_waterUndo.Count == 0 || _waterLayer == null) return;
        _waterRedo.Push(CloneOverlay(_waterLayer));
        RestoreWater(_waterUndo.Pop());
        Status = "Undid the last water edit.";
    }

    /// <summary>Reapply the last undone edit.</summary>
    public void RedoWater()
    {
        if (_waterRedo.Count == 0 || _waterLayer == null) return;
        _waterUndo.Push(CloneOverlay(_waterLayer));
        RestoreWater(_waterRedo.Pop());
        Status = "Redid the water edit.";
    }

    /// <summary>Make <paramref name="overlay"/> the live layer: the selection's feature identities changed, so clear it,
    /// rebuild the list, hand the canvas the restored instance, and save.</summary>
    private void RestoreWater(WaterOverlay overlay)
    {
        _waterLayer = overlay;
        _waterBaseline = CloneOverlay(overlay);
        _selectedWaterFeature = null;
        Raise(nameof(SelectedWaterFeature));
        WaterSelectPush?.Invoke(null);
        RebuildWaterList();
        WaterEditPush?.Invoke();
        SaveWaterOverlay();
        CommandManager.InvalidateRequerySuggested();
    }

    private static WaterOverlay CloneOverlay(WaterOverlay o) => new(o.Features.Select(f => f.Clone()).ToList());

    /// <summary>Called by the map when a click selects (or clears) a feature; mirror it in the list without re-pushing.</summary>
    public void WaterSelectedFromMap(WaterFeature? f)
    {
        var vm = f == null ? null : WaterFeatures.FirstOrDefault(w => ReferenceEquals(w.Model, f));
        if (ReferenceEquals(_selectedWaterFeature, vm)) return;
        _selectedWaterFeature = vm;
        Raise(nameof(SelectedWaterFeature));
    }

    /// <summary>Called by the map when a draw finishes or is cancelled: reflect it in the toggles.</summary>
    public void OnWaterDrawEnded()
    {
        if (Set(ref _drawMode, MapView.WaterDrawMode.None))
        {
            Raise(nameof(MapWaterDrawMode));
            Raise(nameof(IsDrawingArea));
            Raise(nameof(IsDrawingPath));
            Raise(nameof(WaterEditHint));
        }
    }

    private void RebuildWaterList()
    {
        var keepId = _selectedWaterFeature?.Model.Id;
        WaterFeatures.Clear();
        if (_waterLayer != null)
            foreach (var f in _waterLayer.Features)
                WaterFeatures.Add(new WaterFeatureVM(f, OnWaterFeatureRetyped));
        _selectedWaterFeature = keepId == null ? null : WaterFeatures.FirstOrDefault(w => w.Model.Id == keepId);
        Raise(nameof(SelectedWaterFeature));
        Raise(nameof(WaterFeatures));
        Raise(nameof(WaterFeaturesLabel));
    }

    /// <summary>A shape was retyped (salt/fresh/name) in the list: persist it and repaint the map so its colour updates.</summary>
    private void OnWaterFeatureRetyped()
    {
        CommitWater();
        WaterEditPush?.Invoke();
    }

    private void SaveWaterOverlay()
    {
        if (_waterLayer == null) return;
        try { _waterLayer.Save(AppPaths.UserWaterOverlay); }
        catch (IOException ex) { FileLog.Write("WARN", $"Water overlay save failed: {ex.Message}"); Status = $"Couldn't save the water overlay: {ex.Message}"; }
    }
}

/// <summary>Binds one editable water feature for the editor list: its kind, fresh/salt and name write through to the
/// model and persist; <see cref="Label"/> describes it.</summary>
public sealed class WaterFeatureVM : ObservableObject
{
    private readonly Action _changed;

    public WaterFeatureVM(WaterFeature model, Action changed) { Model = model; _changed = changed; }

    public WaterFeature Model { get; }

    public string Kind
    {
        get => Model.Kind;
        set { if (Model.Kind == value) return; Model.Kind = value ?? ""; Raise(); Raise(nameof(Label)); _changed(); }
    }

    public bool IsSalt
    {
        get => Model.IsSalt;
        set { var w = value ? "salt" : "fresh"; if (Model.Water == w) return; Model.Water = w; Raise(); Raise(nameof(Label)); _changed(); }
    }

    public string Name
    {
        get => Model.Name;
        set { if (Model.Name == value) return; Model.Name = value ?? ""; Raise(); Raise(nameof(Label)); _changed(); }
    }

    public bool IsPath => Model.Geometry == WaterGeometry.Path;

    public string Label =>
        $"{(string.IsNullOrWhiteSpace(Model.Name) ? Model.Kind : Model.Name)} · {(Model.IsSalt ? "salt" : "fresh")} · {Model.Points.Count} pts{(IsPath ? " · path" : "")}";
}
