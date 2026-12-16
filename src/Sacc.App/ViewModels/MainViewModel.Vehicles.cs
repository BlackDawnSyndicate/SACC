using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Input;
using Sacc.App.Infrastructure;
using Sacc.Core.Model;

namespace Sacc.App.ViewModels;

/// <summary>
/// The Vehicles tab of the Map's right bar: the list of spawned vehicles (from #ListSpawnedVehicles),
/// kept in step with the map's highlight, plus per-vehicle actions (teleport to, destroy) and the
/// mounted-vehicle property command. The Car ID filter (MainViewModel.Gm.cs) narrows both the list and the map.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The vehicles the list binds to; mirrors <c>_profile.Vehicles</c>, rebuilt whenever that is replaced.</summary>
    public ObservableCollection<VehicleRecord> VehicleItems { get; } = new();
    public ListCollectionView VehiclesView { get; private set; } = null!;

    private void InitVehicles()
    {
        foreach (var v in _profile.Vehicles) VehicleItems.Add(v);
        VehiclesView = new ListCollectionView(VehicleItems) { Filter = o => VehicleVisible((VehicleRecord)o) };
    }

    /// <summary>The list shows every vehicle, or just those whose ID starts with the Car ID filter (same as the map).</summary>
    private bool VehicleVisible(VehicleRecord v) =>
        _mapVehicleIdFilter.Length == 0 || v.Id.StartsWith(_mapVehicleIdFilter, StringComparison.OrdinalIgnoreCase);

    /// <summary>Repopulate the bound list from <c>_profile.Vehicles</c> after a Refresh/Paste, keeping the selection if it survived.</summary>
    public void RebuildVehicleItems()
    {
        var keep = SelectedVehicle;
        VehicleItems.Clear();
        foreach (var v in _profile.Vehicles) VehicleItems.Add(v);
        SelectedVehicle = keep == null ? null
            : VehicleItems.FirstOrDefault(v => ReferenceEquals(v, keep) || (v.Id.Length > 0 && v.Id == keep.Id));
        VehiclesView.Refresh();
    }

    private VehicleRecord? _selectedVehicle;
    public VehicleRecord? SelectedVehicle
    {
        get => _selectedVehicle;
        set
        {
            if (!Set(ref _selectedVehicle, value)) return;
            if (value != null) NoteTarget(TargetKind.Vehicle);
            CommandManager.InvalidateRequerySuggested();
            Raise(nameof(SelectedVehicleLabel));
            SelectedVehicleChanged?.Invoke();
        }
    }

    /// <summary>Raised when the selected vehicle changes, so the map can refresh its highlight.</summary>
    public event Action? SelectedVehicleChanged;
    /// <summary>Raised by "Show on map" to recenter on the selected vehicle.</summary>
    public event Action<VehicleRecord>? CenterOnVehicleRequested;

    /// <summary>Select a vehicle picked on the map: highlight it everywhere (centring is never automatic).</summary>
    public void SelectVehicleFromMap(VehicleRecord v) => SelectedVehicle = v;

    public string SelectedVehicleLabel
    {
        get
        {
            if (SelectedVehicle is not { } v) return "No vehicle selected";
            var owner = v.OwnerSteamId.Length == 0 ? "unowned"
                : Players.FirstOrDefault(p => p.SteamId == v.OwnerSteamId) is { Nickname.Length: > 0 } o ? o.Nickname : v.OwnerSteamId;
            return $"{v.Display} · {owner}";
        }
    }

    // ---- the property to set on the vehicle you're currently mounted in (not the selected one)

    /// <summary>The vehicle properties offered in the dropdown.</summary>
    public IReadOnlyList<string> MountedProperties { get; } = new[] { "Health", "Fuel", "Battery" };

    private string _selectedMountedProperty = "Health";
    public string SelectedMountedProperty
    {
        get => _selectedMountedProperty;
        set { if (Set(ref _selectedMountedProperty, value)) CommandManager.InvalidateRequerySuggested(); }
    }

    private string _mountedValue = "";
    public string MountedValue { get => _mountedValue; set { if (Set(ref _mountedValue, value)) CommandManager.InvalidateRequerySuggested(); } }

    /// <summary>Values "Set Full"/"Set Empty" send. The command's scale is undocumented; 100/0 is our assumption.</summary>
    private const string FullValue = "100";
    private const string EmptyValue = "0";

    private ICommand? _teleportToVehicle, _deleteVehicle, _setMountedFull, _setMountedEmpty, _setMountedValue, _showVehicleLocation;

    public ICommand TeleportToVehicleCommand => _teleportToVehicle ??= new AsyncCommand(
        () => RunCatalogAsync("teleport-to-vehicle", new() { ["id"] = SelectedVehicle!.Id }),
        () => SelectedVehicle is { Id.Length: > 0 });

    public ICommand DeleteVehicleCommand => _deleteVehicle ??= new AsyncCommand(
        async () =>
        {
            if (SelectedVehicle is not { Id.Length: > 0 } v) return;
            if (!_confirm($"Destroy vehicle {v.Display}?\n\nThis removes it from the server and can't be undone.")) return;
            await RunCatalogAsync("destroy-vehicle", new() { ["id"] = v.Id });
            if (!Settings.DryRun) Status = $"Sent #DestroyVehicle for {v.Display}. Press Refresh to update the list.";
        },
        () => SelectedVehicle is { Id.Length: > 0 });

    public ICommand SetMountedFullCommand => _setMountedFull ??= new AsyncCommand(() => SetMountedAsync(FullValue));
    public ICommand SetMountedEmptyCommand => _setMountedEmpty ??= new AsyncCommand(() => SetMountedAsync(EmptyValue));
    public ICommand SetMountedValueCommand => _setMountedValue ??= new AsyncCommand(
        () => SetMountedAsync(MountedValue),
        () => !string.IsNullOrWhiteSpace(MountedValue));

    /// <summary>Send #SetMountedVehicleProperty for the chosen property. Setting Health to 0 destroys the
    /// vehicle you're mounted in, so that case asks first (unless the user ticked "Don't show this again").</summary>
    private async Task SetMountedAsync(string value)
    {
        var prop = SelectedMountedProperty;
        if (prop.Equals("Health", StringComparison.OrdinalIgnoreCase) && IsZeroValue(value)
            && !Settings.SuppressDestroyVehiclePrompt)
        {
            var (ok, dontAskAgain) = _confirmDontShowAgain(
                "Destroy this vehicle?\n\nSetting Health to 0 destroys the vehicle you're currently mounted in. This can't be undone.");
            if (!ok) return;
            if (dontAskAgain) { Settings.SuppressDestroyVehiclePrompt = true; Save(); }
        }
        await RunCatalogAsync("set-mounted-vehicle-property", new() { ["property"] = prop, ["value"] = value });
    }

    private static bool IsZeroValue(string v) =>
        double.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? d == 0 : v.Trim() == "0";

    public ICommand ShowVehicleLocationCommand => _showVehicleLocation ??= new RelayCommand(
        () => { if (SelectedVehicle is { } v) CenterOnVehicleRequested?.Invoke(v); },
        () => SelectedVehicle != null);
}
