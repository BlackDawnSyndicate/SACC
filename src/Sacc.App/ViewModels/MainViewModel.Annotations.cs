using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using Sacc.App.Infrastructure;
using Sacc.App.Map;
using Sacc.Core;

namespace Sacc.App.ViewModels;

/// <summary>
/// The Map tab's hand-drawn annotations layer: draw your own areas and paths on the map, label and colour them, and save
/// them to your own <see cref="AppPaths.UserAnnotations"/> copy (per edition). Unlike the dev-only water editor this is a
/// shipped tool in every edition — your own markup, not source data. Edits land as GeoJSON so the layer is portable.
/// </summary>
public sealed partial class MainViewModel
{
    private AnnotationLayer? _annLayer;
    private bool _annTried;

    // Undo history: a snapshot of the layer is banked after every committed edit, so Ctrl+Z (or the Undo button) can
    // roll the whole layer back a step. _annBaseline mirrors the last committed state.
    private readonly Stack<AnnotationLayer> _annUndo = new();
    private readonly Stack<AnnotationLayer> _annRedo = new();
    private AnnotationLayer? _annBaseline;
    private const int AnnUndoCap = 40;

    /// <summary>The annotations layer (lazy: your saved copy, or an empty layer to draw onto).</summary>
    public AnnotationLayer? AnnotationsLayer
    {
        get { EnsureAnnotations(); return _annLayer; }
    }

    /// <summary>The layer's shapes, wrapped for the editor list (label, colour, delete). Rebuilt on add/remove.</summary>
    public ObservableCollection<AnnotationVM> Annotations { get; } = new();

    private void EnsureAnnotations()
    {
        if (_annTried) return;
        _annTried = true;
        try
        {
            if (File.Exists(AppPaths.UserAnnotations)) _annLayer = AnnotationLayer.Load(AppPaths.UserAnnotations);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            FileLog.Write("WARN", $"Annotations unreadable: {ex.Message}");
        }

        _annLayer ??= AnnotationLayer.Empty();
        RebuildAnnotationList();
        _annBaseline = CloneAnnotations(_annLayer);
    }

    /// <summary>Map tab: whether your annotations are drawn (the Overlays toggle). On by default.</summary>
    public bool MapShowAnnotations
    {
        get => Settings.MapShowAnnotations;
        set { if (value == Settings.MapShowAnnotations) return; Settings.MapShowAnnotations = value; Raise(); Save(); MapChanged?.Invoke(); }
    }

    private bool _annEditMode;
    /// <summary>Turns the map's annotation-editing handles on; also forces the annotations layer visible.</summary>
    public bool MapAnnotateMode
    {
        get => _annEditMode;
        set
        {
            if (!Set(ref _annEditMode, value)) return;
            if (value) { EnsureAnnotations(); MapShowAnnotations = true; MapWaterEditMode = false; }
            else MapAnnotationDrawMode = MapView.ShapeDrawMode.None;
            Raise(nameof(AnnotationEditHint));
            AnnotationEditPush?.Invoke();
        }
    }

    private MapView.ShapeDrawMode _annDrawMode;
    /// <summary>Which new shape (if any) is being traced by clicking the map.</summary>
    public MapView.ShapeDrawMode MapAnnotationDrawMode
    {
        get => _annDrawMode;
        set
        {
            if (!Set(ref _annDrawMode, value)) return;
            Raise(nameof(IsDrawingAnnotationArea));
            Raise(nameof(IsDrawingAnnotationPath));
            Raise(nameof(AnnotationEditHint));
            AnnotationEditPush?.Invoke();
        }
    }

    public bool IsDrawingAnnotationArea => _annDrawMode == MapView.ShapeDrawMode.Area;
    public bool IsDrawingAnnotationPath => _annDrawMode == MapView.ShapeDrawMode.Path;

    /// <summary>What the editor can do right now, shown under the controls.</summary>
    public string AnnotationEditHint => _annDrawMode switch
    {
        MapView.ShapeDrawMode.Area => "Click to place the outline; double-click or Enter to close it, Esc to cancel, Backspace to undo a point.",
        MapView.ShapeDrawMode.Path => "Click to lay the path; double-click or Enter to finish, Esc to cancel, Backspace to undo a point.",
        _ when _annEditMode => "Click a shape to select it. Drag a vertex to move it, a midpoint dot to add one, right-click a vertex to delete it. Drag the shape to move it whole; Delete removes it. Ctrl+Z undoes.",
        _ => "Turn on Edit annotations to reshape your markup by hand.",
    };

    public string AnnotationsLabel => $"Shapes ({Annotations.Count})";

    /// <summary>Push edit-mode / draw-mode / layer onto the map canvas (set up in MainWindow).</summary>
    public event Action? AnnotationEditPush;
    /// <summary>Push the selected shape onto the map canvas (list → map).</summary>
    public event Action<Annotation?>? AnnotationSelectPush;

    private AnnotationVM? _selectedAnnotation;
    public AnnotationVM? SelectedAnnotation
    {
        get => _selectedAnnotation;
        set { if (Set(ref _selectedAnnotation, value)) { AnnotationSelectPush?.Invoke(value?.Model); RecomputeAreaTargeting(); Raise(nameof(CanAddWatchbox)); } }
    }

    private ICommand? _newAnnArea, _newAnnPath, _deleteAnn, _undoAnn, _redoAnn;

    public ICommand UndoAnnotationCommand => _undoAnn ??= new RelayCommand(UndoAnnotation, () => _annUndo.Count > 0);
    public ICommand RedoAnnotationCommand => _redoAnn ??= new RelayCommand(RedoAnnotation, () => _annRedo.Count > 0);

    public ICommand NewAnnotationAreaCommand => _newAnnArea ??= new RelayCommand(() =>
    {
        MapAnnotateMode = true;
        MapAnnotationDrawMode = IsDrawingAnnotationArea ? MapView.ShapeDrawMode.None : MapView.ShapeDrawMode.Area;
    });

    public ICommand NewAnnotationPathCommand => _newAnnPath ??= new RelayCommand(() =>
    {
        MapAnnotateMode = true;
        MapAnnotationDrawMode = IsDrawingAnnotationPath ? MapView.ShapeDrawMode.None : MapView.ShapeDrawMode.Path;
    });

    public ICommand DeleteAnnotationCommand => _deleteAnn ??= new RelayCommand(p =>
    {
        var vm = (p as AnnotationVM) ?? _selectedAnnotation;
        if (vm == null || _annLayer == null || vm.Model.Locked) return;
        _annLayer.Shapes.Remove(vm.Model);
        SelectedAnnotation = null;
        AnnotationSelectPush?.Invoke(null);
        CommitAnnotations();
    }, p => (p as AnnotationVM ?? _selectedAnnotation) is { Model.Locked: false });

    /// <summary>Called by the map after a vertex/shape edit: bank it for undo, save, and refresh the list if the count changed.</summary>
    public void AnnotationEdited() => CommitAnnotations();

    /// <summary>Bank the layer's pre-edit state for undo, drop any redo branch, then save (and refresh the list when a
    /// shape was added or removed). Every edit that persists — map vertex/shape edits, list delete, relabel/recolour —
    /// funnels through here, so undo covers them all.</summary>
    private void CommitAnnotations()
    {
        if (_annLayer == null) return;

        if (_annBaseline != null)
        {
            _annUndo.Push(_annBaseline);
            if (_annUndo.Count > AnnUndoCap)
            {
                var newest = _annUndo.Take(AnnUndoCap).ToList();   // Stack enumerates newest-first
                _annUndo.Clear();
                for (var i = newest.Count - 1; i >= 0; i--) _annUndo.Push(newest[i]);
            }
        }

        _annRedo.Clear();
        _annBaseline = CloneAnnotations(_annLayer);

        if (_annLayer.Shapes.Count != Annotations.Count) RebuildAnnotationList();
        else RecomputeAreaTargeting();   // geometry moved but count is unchanged; refresh occupancy
        SaveAnnotations();
        CommandManager.InvalidateRequerySuggested();
    }

    public void UndoAnnotation()
    {
        if (_annUndo.Count == 0 || _annLayer == null) return;
        _annRedo.Push(CloneAnnotations(_annLayer));
        RestoreAnnotations(_annUndo.Pop());
        Status = "Undid the last annotation edit.";
    }

    public void RedoAnnotation()
    {
        if (_annRedo.Count == 0 || _annLayer == null) return;
        _annUndo.Push(CloneAnnotations(_annLayer));
        RestoreAnnotations(_annRedo.Pop());
        Status = "Redid the annotation edit.";
    }

    private void RestoreAnnotations(AnnotationLayer layer)
    {
        _annLayer = layer;
        _annBaseline = CloneAnnotations(layer);
        _selectedAnnotation = null;
        Raise(nameof(SelectedAnnotation));
        AnnotationSelectPush?.Invoke(null);
        RebuildAnnotationList();
        AnnotationEditPush?.Invoke();
        SaveAnnotations();
        CommandManager.InvalidateRequerySuggested();
    }

    private static AnnotationLayer CloneAnnotations(AnnotationLayer l) => new(l.Shapes.Select(s => s.Clone()).ToList());

    /// <summary>Called by the map when a click selects (or clears) a shape; mirror it in the list without re-pushing.</summary>
    public void AnnotationSelectedFromMap(Annotation? a)
    {
        var vm = a == null ? null : Annotations.FirstOrDefault(w => ReferenceEquals(w.Model, a));
        if (ReferenceEquals(_selectedAnnotation, vm)) return;
        _selectedAnnotation = vm;
        Raise(nameof(SelectedAnnotation));
    }

    /// <summary>Called by the map when a draw finishes or is canceled: reflect it in the toggles.</summary>
    public void OnAnnotationDrawEnded()
    {
        if (Set(ref _annDrawMode, MapView.ShapeDrawMode.None))
        {
            Raise(nameof(MapAnnotationDrawMode));
            Raise(nameof(IsDrawingAnnotationArea));
            Raise(nameof(IsDrawingAnnotationPath));
            Raise(nameof(AnnotationEditHint));
        }
    }

    private void RebuildAnnotationList()
    {
        var keepId = _selectedAnnotation?.Model.Id;
        Annotations.Clear();
        if (_annLayer != null)
            foreach (var a in _annLayer.Shapes)
                Annotations.Add(new AnnotationVM(a, OnAnnotationRetyped));
        _selectedAnnotation = keepId == null ? null : Annotations.FirstOrDefault(w => w.Model.Id == keepId);
        Raise(nameof(SelectedAnnotation));
        Raise(nameof(Annotations));
        Raise(nameof(AnnotationsLabel));
        RecomputeAreaTargeting();   // fresh VMs start at 0 occupancy; fill them in
    }

    /// <summary>A shape was relabelled/recoloured in the list: persist it and repaint the map so its look updates.</summary>
    private void OnAnnotationRetyped()
    {
        CommitAnnotations();
        AnnotationEditPush?.Invoke();
    }

    private void SaveAnnotations()
    {
        if (_annLayer == null) return;
        try { _annLayer.Save(AppPaths.UserAnnotations); }
        catch (IOException ex) { FileLog.Write("WARN", $"Annotations save failed: {ex.Message}"); Status = $"Couldn't save your annotations: {ex.Message}"; }
    }
}

/// <summary>Binds one annotation for the editor list: its label and colour write through to the model and persist;
/// <see cref="Summary"/> describes it.</summary>
public sealed class AnnotationVM : ObservableObject
{
    private readonly Action _changed;

    public AnnotationVM(Annotation model, Action changed) { Model = model; _changed = changed; }

    public Annotation Model { get; }

    public string Label
    {
        get => Model.Label;
        set { if (Model.Label == value) return; Model.Label = value ?? ""; Raise(); Raise(nameof(Summary)); _changed(); }
    }

    public string Color
    {
        get => Model.Color;
        set { if (Model.Color == value) return; Model.Color = value ?? ""; Raise(); _changed(); }
    }

    /// <summary>Locked shapes can't be reshaped, moved or deleted; the lock button in the list sets this.</summary>
    public bool Locked
    {
        get => Model.Locked;
        set { if (Model.Locked == value) return; Model.Locked = value; Raise(); _changed(); }
    }

    public bool IsPath => Model.Geometry == AnnotationGeometry.Path;
    public bool IsArea => Model.IsArea;

    private int _occupancy;
    /// <summary>How many online players are currently inside this area (areas only); set by the targeting pass.</summary>
    public int Occupancy { get => _occupancy; set { if (Set(ref _occupancy, value)) Raise(nameof(OccupancyText)); } }

    /// <summary>The "N in" badge for an occupied area, blank otherwise (paths, empty areas, no player data).</summary>
    public string OccupancyText => IsArea && _occupancy > 0 ? $"{_occupancy} in" : "";

    public string Summary =>
        $"{(string.IsNullOrWhiteSpace(Model.Label) ? (IsPath ? "path" : "area") : Model.Label)} · {Model.Points.Count} pts{(IsPath ? " · path" : "")}";
}
