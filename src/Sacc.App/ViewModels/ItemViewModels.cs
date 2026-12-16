using Sacc.App.Infrastructure;
using Sacc.Core.Model;

namespace Sacc.App.ViewModels;

/// <summary>One row in the Spawner's category filter: a category name and how many codes fall in it.</summary>
public sealed record CategoryOption(string Name, int Count)
{
    public string Display => $"{Name}  ({Count})";
}

/// <summary>
/// One queued item in the Spawner's "To spawn" basket: a code plus the amount and resolved stack captured
/// from the Spawner's settings when it was added, so later setting changes don't alter an already-queued line.
/// </summary>
public sealed class SpawnQueueItem
{
    public string Code { get; init; } = "";
    public string Amount { get; init; } = "1";
    public string Stack { get; init; } = "";
    public string Summary => Stack.Length > 0 ? $"{Amount}×  {Code}   (stack {Stack})" : $"{Amount}×  {Code}";
}

/// <summary>
/// Display-ready details for the item selected in the Spawner: a readable title, its category and (when a
/// metadata file is loaded) weight, size, rarity, trader prices, fame and DLC. Stat strings fall back to an
/// em dash; <see cref="HasMeta"/> is false when no metadata file covers the code, so the UI can hide the grid
/// rather than show a wall of dashes.
/// </summary>
public sealed class ItemDetails
{
    public const string Dash = "—";

    public string Code { get; init; } = "";
    public string Title { get; init; } = "";
    public string Category { get; init; } = "";
    public bool HasMeta { get; init; }
    public string? Description { get; init; }
    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);

    public string Weight { get; init; } = Dash;
    public string Size { get; init; } = Dash;
    public string Rarity { get; init; } = Dash;
    public string Buy { get; init; } = Dash;
    public string Sell { get; init; } = Dash;
    public string Fame { get; init; } = Dash;
    public string Dlc { get; init; } = Dash;
}

public sealed class ParamFieldViewModel : ObservableObject
{
    private readonly Action _changed;
    private string _value;

    public ParamFieldViewModel(ParamDef def, Action changed)
    {
        Def = def;
        _changed = changed;
        _value = def.Default ?? "";
    }

    public ParamDef Def { get; }
    public string Label => Def.Optional ? $"{Def.Name} (optional)" : Def.Name;
    public string Hint => Def.Source switch
    {
        ParamSource.MyLocation => "filled from your last Ctrl+C",
        ParamSource.Target => "filled from your current target",
        _ => TypedHint,
    };

    private string TypedHint => Def.Hint ?? Def.Kind switch
    {
        ParamKind.Player => "SteamID64 or name",
        ParamKind.Integer => "whole number",
        ParamKind.Number => "number",
        ParamKind.Message => "free text",
        _ => "",
    };

    public string Value
    {
        get => _value;
        set { if (Set(ref _value, value)) { Raise(nameof(BoolValue)); _changed(); } }
    }

    public bool BoolValue
    {
        get => bool.TryParse(_value, out var b) && b;
        set => Value = value ? "true" : "false";
    }
}

public sealed class MacroViewModel : ObservableObject
{
    private string _name;
    private string _script;

    public MacroViewModel(Macro m) { _name = m.Name; _script = m.Script; }

    public string Name { get => _name; set => Set(ref _name, value); }
    public string Script { get => _script; set => Set(ref _script, value); }

    public Macro ToModel() => new() { Name = Name, Script = Script };
}
