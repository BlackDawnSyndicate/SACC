using System.Collections.ObjectModel;
using System.Windows.Input;
using Sacc.App.Infrastructure;
using Sacc.Core;
using Sacc.Core.Intel;

namespace Sacc.App.ViewModels;

/// <summary>
/// Phase D watchboxes (slice D2): if-then rules over your drawn areas. Arm an area and SACC alerts you when a
/// player enters or leaves it. Evaluation runs each time the players refresh: it computes who is inside each
/// armed area (<see cref="Geo.PointInPolygon(System.Collections.Generic.IReadOnlyList{ValueTuple{double, double}}, Sacc.Core.Model.Vec3)"/>)
/// and hands it to the pure <see cref="WatchboxEngine"/>, which diffs against the previous tick and emits the
/// crossings. Each alert is raised on <see cref="WatchboxAlerted"/> for the window to surface (notice + chime).
/// Rules persist in the profile. Driven off the live reads, like the targeting occupancy.
/// </summary>
public sealed partial class MainViewModel
{
    private readonly WatchboxEngine _watchEngine = new();
    private ObservableCollection<WatchboxVM>? _watchboxVMs;
    private ICommand? _addWatch, _removeWatch;

    /// <summary>Raised when a watchbox fires (player crossed a watched area's edge); the window shows it.</summary>
    public event Action<WatchboxAlert>? WatchboxAlerted;

    /// <summary>The watchbox rules, wrapped for the Watch list.</summary>
    public ObservableCollection<WatchboxVM> Watchboxes
    {
        get { if (_watchboxVMs == null) BuildWatchboxList(); return _watchboxVMs!; }
    }

    public string WatchboxesLabel => $"Watchboxes ({Settings.Watchboxes.Count})";
    public bool HasWatchboxes => Settings.Watchboxes.Count > 0;

    /// <summary>Whether "Watch this area" can act: an area annotation is selected.</summary>
    public bool CanAddWatchbox => _selectedAnnotation is { IsArea: true };

    /// <summary>Play a chime when a watchbox fires (on top of the on-map notice). Persisted.</summary>
    public bool WatchboxChimeEnabled
    {
        get => Settings.WatchboxChime;
        set { if (value == Settings.WatchboxChime) return; Settings.WatchboxChime = value; Raise(); Save(); }
    }

    public ICommand AddWatchboxCommand => _addWatch ??= new RelayCommand(AddWatchboxForSelectedArea, () => CanAddWatchbox);
    public ICommand RemoveWatchboxCommand => _removeWatch ??= new RelayCommand(p => { if (p is WatchboxVM vm) RemoveWatchbox(vm); });

    private void BuildWatchboxList()
    {
        _watchboxVMs ??= new ObservableCollection<WatchboxVM>();
        _watchboxVMs.Clear();
        EnsureAnnotations();
        foreach (var box in Settings.Watchboxes)
            _watchboxVMs.Add(new WatchboxVM(box, AreaLabelFor(box.AreaId), OnWatchboxChanged));
        Raise(nameof(Watchboxes));
        Raise(nameof(WatchboxesLabel));
        Raise(nameof(HasWatchboxes));
    }

    private string AreaLabelFor(string areaId)
    {
        var a = _annLayer?.Shapes.FirstOrDefault(s => s.Id == areaId);
        return a == null ? "(deleted area)" : string.IsNullOrWhiteSpace(a.Label) ? "area" : a.Label;
    }

    private void AddWatchboxForSelectedArea()
    {
        if (_selectedAnnotation is not { IsArea: true } sel) return;
        var box = new Watchbox
        {
            Id = Watchbox.NewId(),
            Name = string.IsNullOrWhiteSpace(sel.Model.Label) ? $"Watchbox {Settings.Watchboxes.Count + 1}" : sel.Model.Label,
            AreaId = sel.Model.Id,
            Trigger = WatchboxTrigger.Enter,
            Enabled = true,
        };
        Settings.Watchboxes.Add(box);
        Save();
        BuildWatchboxList();
        EvaluateWatchboxes();   // seed the baseline now so nobody already inside fires on the next refresh
        Status = $"Watching \"{box.Name}\".";
    }

    private void RemoveWatchbox(WatchboxVM vm)
    {
        Settings.Watchboxes.Remove(vm.Model);
        Save();
        BuildWatchboxList();
        EvaluateWatchboxes();
    }

    private void OnWatchboxChanged()
    {
        Save();
        EvaluateWatchboxes();   // re-seed on an enable/disable or trigger change
    }

    /// <summary>
    /// Evaluate every enabled watchbox against the current online players and surface the crossings. Called on
    /// each player refresh. Cheap: armed areas × online players point-in-polygon.
    /// </summary>
    public void EvaluateWatchboxes()
    {
        var boxes = Settings.Watchboxes;
        if (boxes.Count == 0) return;
        EnsureAnnotations();

        var areas = _annLayer?.Shapes.Where(s => s.IsArea && s.Points.Count >= 3)
            .GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());

        var online = Players
            .Where(p => p.Location is not null && _profile.PlayersListedAt is { } at && p.LastSeen >= at)
            .ToList();

        var insideNow = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var box in boxes)
        {
            if (!box.Enabled) continue;
            if (areas == null || !areas.TryGetValue(box.AreaId, out var area)) continue;   // area gone → engine sees empty
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in online)
                if (p.SteamId.Length > 0 && Geo.PointInPolygon(area.Points, p.Location!.Value))
                {
                    set.Add(p.SteamId);
                    names[p.SteamId] = string.IsNullOrWhiteSpace(p.Nickname) ? p.SteamId : p.Nickname;
                }
            insideNow[box.Id] = set;
        }

        foreach (var alert in _watchEngine.Evaluate(boxes, insideNow, names))
        {
            WatchboxAlerted?.Invoke(alert);
            Status = alert.Message;
        }
    }
}

/// <summary>Binds one watchbox for the Watch list: enable toggle, trigger choice, and the area it watches.</summary>
public sealed class WatchboxVM : ObservableObject
{
    private readonly Action _changed;

    public WatchboxVM(Watchbox model, string areaLabel, Action changed)
    {
        Model = model;
        _areaLabel = areaLabel;
        _changed = changed;
    }

    public Watchbox Model { get; }

    private string _areaLabel;
    public string AreaLabel { get => _areaLabel; set { if (Set(ref _areaLabel, value)) Raise(nameof(Summary)); } }

    public string Name => string.IsNullOrWhiteSpace(Model.Name) ? "Watchbox" : Model.Name;

    public bool Enabled
    {
        get => Model.Enabled;
        set { if (Model.Enabled == value) return; Model.Enabled = value; Raise(); _changed(); }
    }

    public string[] TriggerChoices { get; } = { "Enter", "Leave", "Both" };

    public string TriggerText
    {
        get => Model.Trigger.ToString();
        set
        {
            if (!Enum.TryParse<WatchboxTrigger>(value, out var t) || t == Model.Trigger) return;
            Model.Trigger = t;
            Raise();
            Raise(nameof(Summary));
            _changed();
        }
    }

    public string Summary
    {
        get
        {
            var how = Model.Trigger switch
            {
                WatchboxTrigger.Both => "enter/leave",
                WatchboxTrigger.Leave => "leave",
                _ => "enter",
            };
            return $"{how} · {_areaLabel}";
        }
    }
}
