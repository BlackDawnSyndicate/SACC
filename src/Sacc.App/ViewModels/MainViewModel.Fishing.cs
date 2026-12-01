using System.Collections.ObjectModel;
using Sacc.App.Infrastructure;
using Sacc.Core;

namespace Sacc.App.ViewModels;

/// <summary>
/// The read-only Fishing map: on top of the finalized water (salt sea + fresh rivers/lakes) it answers "what can I
/// catch here, now?" and "where and when can I catch &lt;species&gt;?". A time-of-day slider (<see cref="FishHour"/>)
/// drives which species are biting, from the mined per-hour activity curves (<see cref="FishData"/>). Tint colours the
/// water by type; scatter sprinkles the active species' icons over their water. Selecting a species highlights its
/// water and its active hours; clicking a water body lists what's biting there now.
/// </summary>
public sealed partial class MainViewModel
{
    private FishData? _fishData;
    private bool _fishTried;

    private FishData Fish
    {
        get { EnsureFish(); return _fishData!; }
    }

    private void EnsureFish()
    {
        if (_fishTried) return;
        _fishTried = true;
        _fishData = FishData.Load(AppPaths.ActiveFishData);
        RebuildFishList();
    }

    /// <summary>The species legend rows, salt first then by name.</summary>
    public ObservableCollection<FishSpeciesVM> FishSpeciesList { get; } = new();

    /// <summary>The raw species list handed to the map canvas (it decides what's active at the slider's hour).</summary>
    public IReadOnlyList<FishSpecies> MapFishSpecies { get { EnsureFish(); return _fishData!.Species; } }

    private bool _mapShowFishing;
    /// <summary>Master switch for the fishing overlay (tint/scatter/legend). Loads the fish data on first use.</summary>
    public bool MapShowFishing
    {
        get => _mapShowFishing;
        set { if (!Set(ref _mapShowFishing, value)) return; if (value) EnsureFish(); MapChanged?.Invoke(); }
    }

    private bool _fishTint = true;
    public bool FishTint { get => _fishTint; set { if (Set(ref _fishTint, value)) MapChanged?.Invoke(); } }

    private bool _fishScatter;
    public bool FishScatter { get => _fishScatter; set { if (Set(ref _fishScatter, value)) MapChanged?.Invoke(); } }

    private double _fishHour = 12;
    /// <summary>Time of day, 0..24, that the slider sets; decides which species are biting.</summary>
    public double FishHour
    {
        get => _fishHour;
        set
        {
            var v = Math.Clamp(value, 0, 24);
            if (!Set(ref _fishHour, v)) return;
            Raise(nameof(FishTimeLabel));
            UpdateFishActive();
            Raise(nameof(FishHereLabel));
            MapChanged?.Invoke();
        }
    }

    public string FishTimeLabel
    {
        get { var h = ((int)_fishHour) % 24; var m = (int)Math.Round((_fishHour - (int)_fishHour) * 60) % 60; return $"{h:00}:{m:00}"; }
    }

    private int Hour => ((int)Math.Round(_fishHour)) % 24;

    private FishSpeciesVM? _selectedFish;
    /// <summary>The species the legend has selected (its water + active window are emphasised on the map).</summary>
    public FishSpeciesVM? SelectedFishSpecies
    {
        get => _selectedFish;
        set { if (!Set(ref _selectedFish, value)) return; FishSelectPush?.Invoke(value?.Model); MapChanged?.Invoke(); }
    }

    // "What's biting here now" — a map click on a water body sets which water type is focused.
    private bool? _fishHereSalt;
    /// <summary>Set by the map when a water body is clicked (true=sea, false=fresh, null=nothing picked).</summary>
    public void FishWaterPicked(bool? salt)
    {
        _fishHereSalt = salt;
        Raise(nameof(FishHereLabel));
    }

    public string FishHereLabel
    {
        get
        {
            if (_fishHereSalt is not { } salt) return "Click a lake, river or the sea to see what's biting there now.";
            var active = Fish.OfWater(salt).Where(s => s.ActiveAt(Hour)).Select(s => s.Display).ToList();
            var where = salt ? "the sea" : "fresh water";
            return active.Count == 0
                ? $"Nothing biting in {where} at {FishTimeLabel}."
                : $"Biting in {where} now ({FishTimeLabel}): {string.Join(", ", active)}.";
        }
    }

    /// <summary>Push the selected species onto the map canvas (legend → map).</summary>
    public event Action<FishSpecies?>? FishSelectPush;

    private void RebuildFishList()
    {
        FishSpeciesList.Clear();
        foreach (var s in (_fishData?.Species ?? Array.Empty<FishSpecies>())
                 .OrderBy(s => !s.IsSalt).ThenBy(s => s.Display, StringComparer.OrdinalIgnoreCase))
            FishSpeciesList.Add(new FishSpeciesVM(s));
        UpdateFishActive();
    }

    private void UpdateFishActive()
    {
        var h = Hour;
        foreach (var vm in FishSpeciesList) vm.SetHour(h);
    }
}

/// <summary>One legend row: a species with its icon, water, size, active-hours window, and whether it's biting at the
/// slider's current time.</summary>
public sealed class FishSpeciesVM : ObservableObject
{
    public FishSpeciesVM(FishSpecies model)
    {
        Model = model;
        ActiveLabel = BuildActiveLabel(model);
    }

    public FishSpecies Model { get; }
    public string Display => Model.Display;
    public string Icon => Model.Icon;
    public bool IsSalt => Model.IsSalt;
    public string WaterLabel => Model.IsSalt ? "Sea · salt" : "Rivers & lakes · fresh";

    public string SizeLabel =>
        (Model.MinMass > 0 ? $"{Model.MinMass:0.##}–{Model.MaxMass:0.##} kg" : $"up to {Model.MaxMass:0.##} kg")
        + $" · to {Model.MaxLength:0} cm";

    /// <summary>When this species is biting (activity ≥ 0.5), as a readable window.</summary>
    public string ActiveLabel { get; }

    /// <summary>Recommended baits, best first (community wiki). Empty-safe.</summary>
    public string BaitLabel =>
        Model.Bait.Count == 0 ? "" : "Bait: " + string.Join(" · ", Model.Bait.Select(b => $"{b.Name} {b.Allure}%"));

    public bool HasBait => Model.Bait.Count > 0;

    private bool _activeNow;
    public bool IsActiveNow { get => _activeNow; private set => Set(ref _activeNow, value); }

    public void SetHour(int hour) => IsActiveNow = Model.ActiveAt(hour);

    private static string BuildActiveLabel(FishSpecies m)
    {
        if (m.Activity.Count != 24) return "activity unknown";
        var on = Enumerable.Range(0, 24).Where(h => m.ActiveAt(h)).ToList();
        if (on.Count == 0) return "rarely biting";
        if (on.Count >= 23) return "bites all day";
        // Contiguous daytime-style window: show first–last active hour.
        return $"bites {on[0]:00}:00–{on[^1]:00}:00";
    }
}
