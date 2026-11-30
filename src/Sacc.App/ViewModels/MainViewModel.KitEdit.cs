using System.Globalization;
using System.Windows.Input;
using Sacc.App.Infrastructure;
using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.App.ViewModels;

/// <summary>Creating kits and adding/removing their items.</summary>
public sealed partial class MainViewModel
{
    private const string DefaultKitFolder = "My kits";
    private ICommand? _newKit, _addKitItem, _removeKitItem;

    public ICommand NewKitCommand => _newKit ??= new RelayCommand(NewKit);
    public ICommand AddKitItemCommand => _addKitItem ??= new RelayCommand(AddKitItem, () => SelectedKit != null && !string.IsNullOrWhiteSpace(NewItemCode));
    public ICommand RemoveKitItemCommand => _removeKitItem ??= new RelayCommand(p => RemoveKitItems(p as System.Collections.IList), _ => SelectedKit != null && SelectedKitItem != null);

    /// <summary>Existing folders, for the kit folder picker.</summary>
    public IReadOnlyList<string> KitFolders =>
        Kits.Select(k => k.Group).Append(DefaultKitFolder).Where(g => g.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();

    public string SelectedKitFolder
    {
        get => SelectedKit?.Group ?? "";
        set
        {
            if (SelectedKit == null || SelectedKit.Group == (value ?? "").Trim()) return;
            SelectedKit.Group = (value ?? "").Trim().Replace('\\', '/');
            SaveKitNameAndFolder();   // folder is metadata: save it now, don't fold it into the item "unsaved changes"
        }
    }

    /// <summary>
    /// Save a kit's name and folder to disk at once — they save immediately rather than waiting for the autosave or a
    /// manual "Save all kits". It's a full save, so any other pending kit edits are written and the unsaved flag clears.
    /// </summary>
    public void SaveKitNameAndFolder()
    {
        if (SelectedKit is null) return;
        Save();
        MarkKitsSaved();
        RefreshKitsView();          // the kit list's name and folder grouping (keeping scroll position)
        Raise(nameof(KitFolders));
        Raise(nameof(SelectedKitFolder));
    }

    private KitItem? _selectedKitItem;
    public KitItem? SelectedKitItem { get => _selectedKitItem; set { if (Set(ref _selectedKitItem, value)) CommandManager.InvalidateRequerySuggested(); } }

    // ---- add-item row

    private string _newItemCode = "";
    public string NewItemCode
    {
        get => _newItemCode;
        set
        {
            if (!Set(ref _newItemCode, value)) return;
            NewItemMatches = string.IsNullOrWhiteSpace(value) ? Array.Empty<string>() : ItemCatalog.Filter(_itemCatalog.Items, value, 60);
            // Hide the suggestions once the box holds exactly one known code.
            NewItemPopupOpen = NewItemMatches.Count > 0
                && !(NewItemMatches.Count == 1 && string.Equals(NewItemMatches[0], value.Trim(), StringComparison.OrdinalIgnoreCase));
            // Float matching rows to the top of the loadout grid as you type (they're tinted, not hidden);
            // this sticks after the popup closes (it's driven by the text) and clears when the text is emptied.
            ApplyKitItemHighlight();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private IReadOnlyList<string> _newItemMatches = Array.Empty<string>();
    public IReadOnlyList<string> NewItemMatches { get => _newItemMatches; private set => Set(ref _newItemMatches, value); }

    private bool _newItemPopupOpen;
    public bool NewItemPopupOpen { get => _newItemPopupOpen; set => Set(ref _newItemPopupOpen, value); }

    private string _newItemAmount = "1";
    public string NewItemAmount { get => _newItemAmount; set => Set(ref _newItemAmount, value); }

    private string _newItemStack = "";
    public string NewItemStack { get => _newItemStack; set => Set(ref _newItemStack, value); }

    private bool _newItemFull;
    public bool NewItemFull { get => _newItemFull; set => Set(ref _newItemFull, value); }

    /// <summary>
    /// Kit.Items is a plain list, so re-raising the property hands the grid the same instance and
    /// it won't redraw. Refreshing the list's default view makes added/removed rows appear.
    /// </summary>
    private void RefreshKitItems()
    {
        if (SelectedKit != null) EditSafe(() => System.Windows.Data.CollectionViewSource.GetDefaultView(SelectedKit.Items)?.Refresh());
        Raise(nameof(SelectedKitItems));
        RefreshKitsView();   // keep the kit list's scroll position (editing re-sorts it)
    }

    /// <summary>Float the loadout rows whose code contains the add-item text to the top of the grid,
    /// keeping every row visible (the XAML tints the matches). Empty text restores the kit's natural order.</summary>
    public void ApplyKitItemHighlight()
    {
        if (SelectedKit == null) return;
        if (System.Windows.Data.CollectionViewSource.GetDefaultView(SelectedKit.Items) is not System.Windows.Data.ListCollectionView view) return;
        EditSafe(() =>
        {
            if (view.Filter != null) view.Filter = null;   // never hide rows (clears any filter an older build left on this view)
            var term = _newItemCode.Trim();
            view.CustomSort = term.Length == 0 ? null : new KitItemMatchComparer(term, SelectedKit.Items);
        });
    }

    /// <summary>
    /// Run a loadout-grid view change (Refresh / CustomSort / Filter), which WPF forbids while the DataGrid has a cell
    /// in an edit transaction ("Refresh is not allowed during an AddNew or EditItem transaction"). If that happens, retry
    /// once the edit settles instead of letting the exception crash the app.
    /// </summary>
    private static void EditSafe(Action viewChange)
    {
        try
        {
            viewChange();
        }
        catch (InvalidOperationException)
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(
                () => { try { viewChange(); } catch (InvalidOperationException) { /* give up quietly */ } },
                System.Windows.Threading.DispatcherPriority.Background);
        }
    }

    /// <summary>Orders rows whose code matches the add-item text first, then the rest, each group kept in the
    /// kit's own order — so matches rise to the top without the other items jumping around.</summary>
    private sealed class KitItemMatchComparer : System.Collections.IComparer
    {
        private readonly string _term;
        private readonly IList<KitItem> _order;
        public KitItemMatchComparer(string term, IList<KitItem> order) { _term = term; _order = order; }

        public int Compare(object? a, object? b)
        {
            var x = a as KitItem;
            var y = b as KitItem;
            bool mx = Matches(x), my = Matches(y);
            if (mx != my) return mx ? -1 : 1;
            return _order.IndexOf(x!).CompareTo(_order.IndexOf(y!));
        }

        private bool Matches(KitItem? it) => it?.Code?.Contains(_term, StringComparison.OrdinalIgnoreCase) == true;
    }

    /// <summary>Put a suggestion into the box (keeps amount/stack as typed).</summary>
    public void PickNewItem(string code)
    {
        _newItemCode = code;
        Raise(nameof(NewItemCode));
        NewItemPopupOpen = false;
        ApplyKitItemHighlight();   // picking a suggestion or clearing the box re-floats the matching rows too
        CommandManager.InvalidateRequerySuggested();
    }

    private void NewKit()
    {
        if (!FlushKitEditsForNavigation()) return;   // settle the current kit's edits before leaving it
        var kit = new Kit
        {
            Name = Kit.UniqueName("New kit", Kits.Select(k => k.Name)),
            // Create it next to the kit you're looking at, so building a set stays in one folder.
            Group = SelectedKit is { Group.Length: > 0 } current ? current.Group : DefaultKitFolder,
        };
        Kits.Add(kit);
        SelectedKit = kit;
        Raise(nameof(SelectedKitFolder));
        Raise(nameof(KitFolders));
        Save();
        Status = $"Created '{kit.Name}' in {kit.Group}. Name it, then add items below.";
    }

    private void AddKitItem()
    {
        var kit = SelectedKit!;
        var code = NewItemCode.Trim();
        if (code.Any(char.IsWhiteSpace)) { Status = "Item codes have no spaces. Pick one from the suggestions."; return; }
        if (!int.TryParse(NewItemAmount, NumberStyles.Integer, CultureInfo.InvariantCulture, out var amount) || amount < 1)
        { Status = "Amount must be a whole number of 1 or more."; return; }
        int? stack = null;
        if (!NewItemFull && !string.IsNullOrWhiteSpace(NewItemStack))
        {
            if (!int.TryParse(NewItemStack, NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) || s < 1)
            { Status = "StackCount must be a whole number of 1 or more (or tick Full)."; return; }
            stack = s;
        }

        // Use the catalog's spelling when the code is known; unknown codes are allowed (new game patches).
        var known = _itemCatalog.Items.FirstOrDefault(c => string.Equals(c, code, StringComparison.OrdinalIgnoreCase));
        var row = kit.AddItem(known ?? code, amount, stack, NewItemFull);

        RefreshKitItems();
        SelectedKitItem = row;
        MarkKitDirty();
        Status = (known == null ? $"Added '{code}', which isn't a known code; check the spelling. " : $"Added {known}. ")
                 + $"Kit now has {kit.Items.Count} item(s).";
        // Keep the code in the box so the highlight stays put — switch kits and add/remove the same item
        // across loadouts without retyping. The added row floats to the top (it matches), and clearing
        // the box (or deleting the text) restores the kit's natural order.
        NewItemPopupOpen = false;
        ApplyKitItemHighlight();
        NewItemAmount = "1";
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Remove the whole selection from the kit (the "Remove item" button passes the grid's SelectedItems);
    /// falls back to the single selected row.</summary>
    private void RemoveKitItems(System.Collections.IList? selected)
    {
        if (SelectedKit is not { } kit) return;
        var doomed = selected?.Cast<KitItem>().ToList() ?? new List<KitItem>();
        if (doomed.Count == 0 && SelectedKitItem is { } single) doomed.Add(single);
        if (doomed.Count == 0) return;

        foreach (var item in doomed) kit.Items.Remove(item);
        SelectedKitItem = null;
        RefreshKitItems();
        MarkKitDirty();
        Status = doomed.Count == 1
            ? $"Removed {doomed[0].Display} from '{kit.Name}'."
            : $"Removed {doomed.Count} items from '{kit.Name}'.";
    }

    /// <summary>
    /// Drag dragged items from the selected kit into <paramref name="target"/>. <paramref name="copy"/> false moves them
    /// (also removed from the source); true copies them (the source keeps its own rows, the target gets fresh copies).
    /// AddAll keeps duplicates, IgnoreDuplicates skips codes the target already has, JustRemove (move only) just removes.
    /// Writes to disk at once (it touches two kits), so it is its own save point — the selected kit becomes clean after.
    /// </summary>
    public void MoveKitItems(Kit target, IReadOnlyList<KitItem> items, KitMoveMode mode, bool copy)
    {
        if (SelectedKit is not { } source || target is null || ReferenceEquals(source, target) || items is not { Count: > 0 })
        {
            return;
        }

        int done = 0, skipped = 0;
        foreach (var item in items)
        {
            if (!source.Items.Contains(item))
            {
                continue;   // not in the source kit any more
            }

            var add = mode != KitMoveMode.JustRemove;
            var duplicate = add && target.Items.Any(t => string.Equals(t.Code, item.Code, StringComparison.OrdinalIgnoreCase));
            if (add && mode == KitMoveMode.IgnoreDuplicates && duplicate)
            {
                skipped++;   // target already has this code: don't add a second copy
            }
            else if (add)
            {
                // Copy gives the target its own instance and leaves the source's row; a move hands the instance over.
                target.Items.Add(copy ? CloneKitItem(item) : item);
                done++;
            }

            if (!copy)
            {
                source.Items.Remove(item);     // a move (and Just Remove) take the row out of the source
                if (!add) done++;              // Just Remove: count the removal
            }
        }

        Save();
        MarkKitsSaved();   // the move/copy is written to disk, so the kits are clean
        SelectedKitItem = null;
        RefreshKitItems();
        RefreshKitsView();       // the kit list's item counts (keeping scroll position)
        var verb = copy ? "Copied" : mode == KitMoveMode.JustRemove ? "Removed" : "Moved";
        Status = mode == KitMoveMode.JustRemove
            ? $"Removed {done} item(s) from '{source.Name}'."
            : skipped > 0
                ? $"{verb} {done} item(s) to '{target.Name}', skipped {skipped} duplicate(s)."
                : $"{verb} {done} item(s) to '{target.Name}'.";
    }

    /// <summary>A fresh copy of a kit item, so a copied row is its own instance (editing it won't change the original).</summary>
    private static KitItem CloneKitItem(KitItem i) => new()
    {
        Code = i.Code, Amount = i.Amount, StackCount = i.StackCount, StackFull = i.StackFull, SahId = i.SahId,
    };
}

/// <summary>How a cross-kit item drag resolves: add every item, skip codes the target already has, or just remove.</summary>
public enum KitMoveMode { AddAll, IgnoreDuplicates, JustRemove }
