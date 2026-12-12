using System.Collections.ObjectModel;
using System.Windows.Input;
using Sacc.App.Game;
using Sacc.App.Infrastructure;
using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.App.ViewModels;

/// <summary>Spawner → Container: build a "#SpawnInventoryFullOf" line (a container filled with stacks of items) and keep presets.</summary>
public sealed partial class MainViewModel
{
    private ICommand? _containerFromPicked, _addPickedToContainer, _addContainerItem, _removeContainerItem, _clearContainer,
                      _spawnContainer, _saveContainer, _removeContainerPreset, _spawnContainerPreset, _pasteContainer;

    public ObservableCollection<string> ContainerItems { get; } = new();
    public ObservableCollection<ContainerPreset> ContainerPresets { get; private set; } = new();

    private void InitContainers()
    {
        ContainerPresets = new(_profile.Containers);
        ContainerItems.CollectionChanged += (_, _) => Raise(nameof(ContainerPreview));
    }

    private string _containerName = "";
    /// <summary>Optional name for the saved container; blank saves under the item summary.</summary>
    public string ContainerName { get => _containerName; set => Set(ref _containerName, value); }

    private string _containerCode = "";
    public string ContainerCode { get => _containerCode; set { if (Set(ref _containerCode, value)) { Raise(nameof(ContainerPreview)); UpdateContainerCodeMatches(value); } } }

    private string _containerOption = "0";
    public string ContainerOption { get => _containerOption; set { if (Set(ref _containerOption, value)) Raise(nameof(ContainerPreview)); } }

    private string _containerNewItem = "";
    public string ContainerNewItem { get => _containerNewItem; set { if (Set(ref _containerNewItem, value)) UpdateContainerItemMatches(value); } }

    // ---- autocomplete for the container code and the contents box, fed from the same item list as the Items tab.

    private static readonly char[] CodeSeparators = { ' ', ',', ';', '\t', '\n', '\r' };
    private static string LastCodeToken(string text)
    {
        var i = text.LastIndexOfAny(CodeSeparators);
        return i < 0 ? text : text[(i + 1)..];
    }
    private static string ReplaceLastCodeToken(string text, string code)
    {
        var i = text.LastIndexOfAny(CodeSeparators);
        return (i < 0 ? "" : text[..(i + 1)]) + code;
    }

    private IReadOnlyList<string> _containerCodeMatches = Array.Empty<string>();
    public IReadOnlyList<string> ContainerCodeMatches { get => _containerCodeMatches; private set => Set(ref _containerCodeMatches, value); }
    private bool _containerCodePopupOpen;
    public bool ContainerCodePopupOpen { get => _containerCodePopupOpen; set => Set(ref _containerCodePopupOpen, value); }

    private void UpdateContainerCodeMatches(string value)
    {
        ContainerCodeMatches = string.IsNullOrWhiteSpace(value) ? Array.Empty<string>() : ItemCatalog.Filter(_itemCatalog.Items, value, 60);
        // Hide the suggestions once the box already holds exactly one known code.
        ContainerCodePopupOpen = ContainerCodeMatches.Count > 0
            && !(ContainerCodeMatches.Count == 1 && string.Equals(ContainerCodeMatches[0], value.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Put a suggestion into the container-code box.</summary>
    public void PickContainerCode(string code)
    {
        ContainerCode = code;
        ContainerCodePopupOpen = false;
    }

    private IReadOnlyList<string> _containerItemMatches = Array.Empty<string>();
    public IReadOnlyList<string> ContainerItemMatches { get => _containerItemMatches; private set => Set(ref _containerItemMatches, value); }
    private bool _containerItemPopupOpen;
    public bool ContainerItemPopupOpen { get => _containerItemPopupOpen; set => Set(ref _containerItemPopupOpen, value); }

    private void UpdateContainerItemMatches(string value)
    {
        // The contents box can hold several codes; suggest against the last one being typed.
        var token = LastCodeToken(value);
        ContainerItemMatches = string.IsNullOrWhiteSpace(token) ? Array.Empty<string>() : ItemCatalog.Filter(_itemCatalog.Items, token, 60);
        ContainerItemPopupOpen = ContainerItemMatches.Count > 0
            && !(ContainerItemMatches.Count == 1 && string.Equals(ContainerItemMatches[0], token.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Replace the last typed code in the contents box with a suggestion, leaving a trailing space to type the next.</summary>
    public void PickContainerItem(string code)
    {
        _containerNewItem = ReplaceLastCodeToken(_containerNewItem, code) + " ";
        Raise(nameof(ContainerNewItem));
        ContainerItemPopupOpen = false;
    }

    private ContainerPreset? _selectedContainerPreset;
    /// <summary>Picking a saved container loads it into the builder.</summary>
    public ContainerPreset? SelectedContainerPreset
    {
        get => _selectedContainerPreset;
        set { if (Set(ref _selectedContainerPreset, value) && value != null) LoadContainer(value); }
    }

    private ContainerPreset CurrentContainer() => new()
    {
        Name = ContainerName.Trim(),
        Container = ContainerCode.Trim(),
        Option = string.IsNullOrWhiteSpace(ContainerOption) ? "0" : ContainerOption.Trim(),
        Items = ContainerItems.ToList(),
    };

    public string ContainerPreview
    {
        get
        {
            var def = ContainerDef();
            if (def == null) return $"The command catalog has no '{ContainerFill.CatalogId}' entry.";
            var r = TemplateRenderer.Render(def, ContainerFill.Values(CurrentContainer()));
            return r.Ok ? r.Text : string.Join("  ", r.Errors);
        }
    }

    private void LoadContainer(ContainerPreset p)
    {
        ContainerName = p.Name;
        ContainerCode = p.Container;
        ContainerOption = p.Option;
        ContainerItems.Clear();
        foreach (var i in p.Items) ContainerItems.Add(i);
    }

    private void AddContainerItems(string? text)
    {
        var added = 0;
        foreach (var code in ContainerFill.SplitCodes(text))
            if (!ContainerItems.Contains(code, StringComparer.OrdinalIgnoreCase)) { ContainerItems.Add(code); added++; }
        Status = added > 0 ? $"Container: {ContainerItems.Count} item(s)." : "Type or pick an item code first (it may already be in the list).";
    }

    public ICommand ContainerFromPickedCommand => _containerFromPicked ??= new RelayCommand(() =>
    {
        if (string.IsNullOrWhiteSpace(ItemCode)) { Status = "Type or pick the container in Items first, e.g. Hiking_Backpack_01_02."; return; }
        ContainerCode = ItemCode.Trim();
    });

    public ICommand AddPickedToContainerCommand => _addPickedToContainer ??= new RelayCommand(() => AddContainerItems(ItemCode));

    public ICommand AddContainerItemCommand => _addContainerItem ??= new RelayCommand(() => { AddContainerItems(ContainerNewItem); ContainerNewItem = ""; });

    public ICommand RemoveContainerItemCommand => _removeContainerItem ??= new RelayCommand(o => { if (o is string s) ContainerItems.Remove(s); });

    public ICommand ClearContainerCommand => _clearContainer ??= new RelayCommand(() => { ContainerName = ""; ContainerCode = ""; ContainerOption = "0"; ContainerItems.Clear(); SelectedContainerPreset = null; });

    public ICommand SpawnContainerCommand => _spawnContainer ??= new AsyncCommand(() => SpawnContainerAsync(CurrentContainer()));

    public ICommand SpawnContainerPresetCommand => _spawnContainerPreset ??= new AsyncCommand(o => o is ContainerPreset p ? SpawnContainerAsync(p) : Task.CompletedTask);

    private Task SpawnContainerAsync(ContainerPreset p)
    {
        return ContainerLine(p, out var def) is { } line ? RunDefAsync(def!, line) : Task.CompletedTask;
    }

    /// <summary>The "#SpawnInventoryFullOf …" line for <paramref name="p"/>; null (with Status set) when it can't be built.</summary>
    private string? ContainerLine(ContainerPreset p, out CommandDef? def)
    {
        def = ContainerDef();
        if (p.Items.Count == 0) { Status = "Add at least one item to fill the container with."; return null; }
        if (def == null) { Status = $"The command catalog has no '{ContainerFill.CatalogId}' entry."; return null; }
        var r = TemplateRenderer.Render(def, ContainerFill.Values(p));
        if (!r.Ok) { Status = $"{def.Name}: {string.Join("  ", r.Errors)}"; return null; }
        return r.Text;
    }

    // ---- containers in kits: a kit row whose code is the whole "#SpawnInventoryFullOf …" line, sent once per Amount

    private ICommand? _containerToKit, _addContainerToKit;

    public string ContainerToKitLabel => SelectedKit is { } k ? $"→ kit '{k.Name}'" : "→ kit";

    /// <summary>Spawner → Container: put the builder's container into the kit selected on the Kits tab.</summary>
    public ICommand ContainerToKitCommand => _containerToKit ??= new RelayCommand(() =>
    {
        if (SelectedKit == null) { Status = "Select a kit on the Kits tab first (or make one with New kit)."; return; }
        AddContainerToKit(SelectedKit, CurrentContainer(), 1);
    });

    private ContainerPreset? _kitContainerChoice;
    /// <summary>Kits tab: the saved container picked for the add-container row.</summary>
    public ContainerPreset? KitContainerChoice { get => _kitContainerChoice; set => Set(ref _kitContainerChoice, value); }

    /// <summary>Kits tab: add the picked saved container, as many as the add row's Amount.</summary>
    public ICommand AddContainerToKitCommand => _addContainerToKit ??= new RelayCommand(() =>
    {
        if (SelectedKit == null) return;
        if (KitContainerChoice == null) { Status = "Pick a saved container first (save one on Spawner → Container)."; return; }
        if (!int.TryParse(NewItemAmount, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var amount) || amount < 1)
        { Status = "Amount must be a whole number of 1 or more."; return; }
        AddContainerToKit(SelectedKit, KitContainerChoice, amount);
    }, () => SelectedKit != null);

    private void AddContainerToKit(Kit kit, ContainerPreset p, int amount)
    {
        if (p.Container.Length == 0) { Status = "The container needs a container code."; return; }
        if (ContainerLine(p, out _) is not { } line) return;
        var row = kit.AddItem(line, amount, null, false);
        RefreshKitItems();
        SelectedKitItem = row;
        MarkKitDirty();
        Status = $"Added {p.Summary} to '{kit.Name}' (×{row.Amount}).";
    }

    private CommandDef? _bundledContainerDef;

    /// <summary>The catalog entry; a catalog copy edited before this entry existed falls back to the bundled one.</summary>
    private CommandDef? ContainerDef()
    {
        if (_catalog.Find(ContainerFill.CatalogId) is { } def) return def;
        if (_bundledContainerDef == null && AppPaths.ActiveCatalog != AppPaths.BundledCatalog)
        {
            try { _bundledContainerDef = JsonStore.LoadCatalog(AppPaths.BundledCatalog).Find(ContainerFill.CatalogId); }
            catch (Exception ex) when (ex is System.IO.IOException or System.Text.Json.JsonException or System.IO.InvalidDataException) { }
        }
        return _bundledContainerDef;
    }

    public ICommand SaveContainerCommand => _saveContainer ??= new RelayCommand(() =>
    {
        var p = CurrentContainer();
        if (p.Container.Length == 0 || p.Items.Count == 0) { Status = "A saved container needs a container code and at least one item."; return; }
        // With a saved container loaded from the list, Save updates it in place — that's how you rename or edit one.
        var idx = _selectedContainerPreset is { } sel ? ContainerPresets.IndexOf(sel) : -1;
        if (idx >= 0) ContainerPresets[idx] = p;
        else
        {
            // A fresh save: replace an identical unnamed preset, otherwise add a new one on top.
            var same = ContainerPresets.FirstOrDefault(c =>
                string.IsNullOrWhiteSpace(c.Name) && string.IsNullOrWhiteSpace(p.Name) &&
                string.Equals(c.Summary, p.Summary, StringComparison.OrdinalIgnoreCase));
            if (same != null) ContainerPresets.Remove(same);
            ContainerPresets.Insert(0, p);
        }
        // Keep the saved preset selected (without re-loading) so a further Save keeps updating it.
        _selectedContainerPreset = p;
        Raise(nameof(SelectedContainerPreset));
        Save();
        Status = $"Saved container {p.DisplayName}.";
    });

    public ICommand RemoveContainerPresetCommand => _removeContainerPreset ??= new RelayCommand(o =>
    {
        if (o is ContainerPreset p) { ContainerPresets.Remove(p); Save(); }
    });

    /// <summary>Drag-reorder: move <paramref name="dragged"/> to where <paramref name="target"/> sits (or to the end when dropped past the rows).</summary>
    public void MoveContainerPreset(ContainerPreset dragged, ContainerPreset? target)
    {
        var from = ContainerPresets.IndexOf(dragged);
        if (from < 0) return;
        var to = target != null ? ContainerPresets.IndexOf(target) : ContainerPresets.Count - 1;
        if (to < 0 || to == from) return;
        ContainerPresets.Move(from, to);
        Save();   // Save() syncs ContainerPresets back into the profile, so the new order persists
    }

    public ICommand PasteContainerCommand => _pasteContainer ??= new RelayCommand(() =>
    {
        var text = GameLink.TryGetClipboardText();
        if (ContainerFill.Parse(text) is not { } p) { Status = "The clipboard doesn't hold a #SpawnInventoryFullOf line."; return; }
        LoadContainer(p);
        Status = $"Loaded {p.Summary} from the clipboard.";
    });
}
