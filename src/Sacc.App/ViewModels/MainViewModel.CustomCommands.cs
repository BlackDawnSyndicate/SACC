using System.IO;
using Sacc.App.Infrastructure;
using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.App.ViewModels;

// Console commands you define yourself. They live in their own file and are merged into the catalog on every load,
// so they show in the Console list alongside the built-in commands and send through the same path.
public sealed partial class MainViewModel
{
    private List<CommandDef> _customCommands = new();

    /// <summary>Ids of every command in the console, used to pick a unique id for a new custom command.</summary>
    public IEnumerable<string> CommandIds => _catalog.Commands.Select(c => c.Id).ToList();

    public bool IsCustomCommand(CommandDef def) => _customCommands.Any(c => c.Id == def.Id);

    // ---- sources for {placeholders}: your own position (Ctrl+C) and the current target

    /// <summary>What you picked most recently. The target is whichever of these was chosen last.</summary>
    private enum TargetKind { None, Vehicle, Player, MapClick }
    private TargetKind _lastTarget = TargetKind.None;

    private void NoteTarget(TargetKind kind)
    {
        _lastTarget = kind;
        if (SelectedCommand != null) UpdatePreview();   // the "Will send" line follows the target as you pick it
    }

    /// <summary>The current target as a position, or null with a reason in <paramref name="problem"/>.</summary>
    private Vec3? ResolveTarget(out string? problem)
    {
        problem = null;
        Vec3? at = _lastTarget switch
        {
            TargetKind.Vehicle => SelectedVehicle?.Location,
            TargetKind.Player => SelectedPlayer is { Location: var l } && l != default ? l : null,
            TargetKind.MapClick => MapPoint,
            _ => null,
        };
        if (at == null)
            problem = _lastTarget switch
            {
                TargetKind.Vehicle => "The selected vehicle has no position yet. Refresh the vehicles list.",
                TargetKind.Player => "The selected player has no position yet. Refresh the players list.",
                TargetKind.MapClick => "The map point has no position yet.",
                _ => "Nothing is targeted. Select a vehicle, a player, or right-click the map.",
            };
        return at;
    }

    /// <summary>The value a non-typed placeholder gets right now, or null with a reason it can't be filled.</summary>
    private string? ResolveSourceValue(ParamDef p, out string? problem)
    {
        problem = null;
        Vec3? at = p.Source switch
        {
            ParamSource.MyLocation => CurrentPosition,
            ParamSource.Target => ResolveTarget(out problem),
            _ => null,
        };
        if (at is { } v) return CustomCommands.Coords(v);
        problem ??= "Your position is not known yet. Press Ctrl+C in the game to copy it.";
        return null;
    }

    private void LoadCustomCommands()
    {
        try
        {
            _customCommands = CustomCommands.Load(AppPaths.UserCustomCommands);
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
        {
            _customCommands = new();
            FileLog.Write("WARN", $"Custom commands skipped: {ex.Message}");
        }

        foreach (var c in _customCommands)
            if (!_catalog.Commands.Any(x => string.Equals(x.Id, c.Id, StringComparison.OrdinalIgnoreCase)))
                _catalog.Commands.Add(c);
    }

    /// <summary>Adds a new custom command, or replaces the one with the same id, and refreshes the console list.</summary>
    public void SaveCustomCommand(CommandDef def)
    {
        var list = _customCommands.Where(c => c.Id != def.Id).ToList();
        list.Add(def);
        WriteCustomCommands(list, $"Saved custom command '{def.Name}'.");
    }

    public void DeleteCustomCommand(string id)
    {
        var name = _customCommands.FirstOrDefault(c => c.Id == id)?.Name ?? id;
        WriteCustomCommands(_customCommands.Where(c => c.Id != id).ToList(), $"Deleted custom command '{name}'.");
    }

    private void WriteCustomCommands(List<CommandDef> list, string done)
    {
        try
        {
            CustomCommands.Save(AppPaths.UserCustomCommands, list);
        }
        catch (IOException ex)
        {
            Status = $"Could not save custom commands: {ex.Message}";
            return;
        }
        LoadCatalog();
        Status = done;
    }
}
