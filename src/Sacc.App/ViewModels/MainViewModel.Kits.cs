using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Data;
using System.Windows.Input;
using Microsoft.Win32;
using Sacc.App.Infrastructure;
using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.App.ViewModels;

public sealed partial class MainViewModel
{
    public ObservableCollection<Kit> Kits { get; private set; } = new();
    public ListCollectionView KitsView { get; private set; } = null!;

    private Kit? _selectedKit;
    public Kit? SelectedKit
    {
        get => _selectedKit;
        set
        {
            // No leave prompt any more: kit edits are global and autosaved (or saved with "Save all kits").
            if (!Set(ref _selectedKit, value)) return;
            Raise(nameof(SelectedKitItems));
            Raise(nameof(SelectedKitFolder));
            Raise(nameof(ContainerToKitLabel));
            SelectedKitItem = null;
            ApplyKitItemHighlight();   // carry the add-item highlight onto the newly selected kit's grid
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>Fresh list each selection so the grid shows edits made by Resolve.</summary>
    public IList<KitItem>? SelectedKitItems => SelectedKit?.Items;

    private string _kitSearch = "";
    public string KitSearch
    {
        get => _kitSearch;
        set { if (Set(ref _kitSearch, value)) KitsView.Refresh(); }
    }

    public ICommand ImportSahFolderCommand { get; private set; } = null!;
    public ICommand ImportSahFilesCommand { get; private set; } = null!;
    public ICommand ResolveKitsCommand { get; private set; } = null!;
    public ICommand SpawnKitCommand { get; private set; } = null!;
    public ICommand KitToMacroCommand { get; private set; } = null!;
    public ICommand CloneKitCommand { get; private set; } = null!;
    public ICommand DeleteKitCommand { get; private set; } = null!;
    public ICommand DeleteKitGroupCommand { get; private set; } = null!;

    /// <summary>
    /// Set by the view to refresh the kit list while keeping its scroll position. Editing a kit re-sorts the list, which
    /// otherwise jumps the view to the top; this lets items shuffle underneath while what you're looking at stays put.
    /// Falls back to a plain refresh before the view wires it.
    /// </summary>
    public Action? KitListRefresh { get; set; }

    /// <summary>Refresh the kit list, keeping the scroll position (see <see cref="KitListRefresh"/>).</summary>
    private void RefreshKitsView()
    {
        if (KitListRefresh is { } refresh) refresh();
        else KitsView.Refresh();
    }

    // ---- collapsed folder groups in the kit list (kept here so the state survives the list's refreshes).
    private readonly HashSet<string> _collapsedKitFolders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>True when the kit folder <paramref name="folder"/> is collapsed in the list.</summary>
    public bool IsKitFolderCollapsed(string? folder) => folder is not null && _collapsedKitFolders.Contains(folder);

    /// <summary>Remember whether a kit folder group is collapsed, so it stays that way as the list re-sorts.</summary>
    public void SetKitFolderCollapsed(string? folder, bool collapsed)
    {
        if (folder is null) return;
        if (collapsed) _collapsedKitFolders.Add(folder);
        else _collapsedKitFolders.Remove(folder);
    }

    private void InitKits()
    {
        Kits = new(_profile.Kits);
        KitsView = new ListCollectionView(Kits) { Filter = MatchesKitSearch };
        KitsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Kit.Group)));
        KitsView.SortDescriptions.Add(new System.ComponentModel.SortDescription(nameof(Kit.Group), System.ComponentModel.ListSortDirection.Ascending));
        KitsView.SortDescriptions.Add(new System.ComponentModel.SortDescription(nameof(Kit.Name), System.ComponentModel.ListSortDirection.Ascending));

        ImportSahFolderCommand = new AsyncCommand(ImportSahFolderAsync);
        ImportSahFilesCommand = new AsyncCommand(ImportSahFilesAsync);
        ResolveKitsCommand = new RelayCommand(ResolveKits, () => Kits.Any(k => k.UnresolvedCount > 0));
        SpawnKitCommand = new AsyncCommand(SpawnKitAsync, () => SelectedKit != null);
        KitToMacroCommand = new RelayCommand(KitToMacro, () => SelectedKit != null);
        CloneKitCommand = new RelayCommand(() =>
        {
            if (!FlushKitEditsForNavigation()) return;   // settle the current kit's edits before leaving it
            var copy = SelectedKit!.Clone(Kits.Select(k => k.Name));
            Kits.Add(copy);
            SelectedKit = copy;
            Save();
            Status = $"Cloned to '{copy.Name}'. Edit its name and items; re-importing the original won't touch it.";
        }, () => SelectedKit != null);
        DeleteKitCommand = new RelayCommand(() =>
        {
            if (SelectedKit != null && _confirm($"Delete kit '{SelectedKit.Label}'?")) { ClearKitDirty(); Kits.Remove(SelectedKit); Save(); }
        }, () => SelectedKit != null);
        DeleteKitGroupCommand = new RelayCommand(() =>
        {
            var group = SelectedKit!.Group;
            var doomed = Kits.Where(k => k.Group == group).ToList();
            if (!_confirm($"Delete all {doomed.Count} kit(s) in '{(group.Length == 0 ? "(no folder)" : group)}'?")) return;
            ClearKitDirty();
            foreach (var k in doomed) Kits.Remove(k);
            Save();
        }, () => SelectedKit != null);
    }

    private bool MatchesKitSearch(object o)
    {
        if (string.IsNullOrWhiteSpace(_kitSearch)) return true;
        var k = (Kit)o;
        return k.Name.Contains(_kitSearch, StringComparison.OrdinalIgnoreCase)
            || k.Group.Contains(_kitSearch, StringComparison.OrdinalIgnoreCase)
            || k.Items.Any(i => i.Code?.Contains(_kitSearch, StringComparison.OrdinalIgnoreCase) == true);
    }

    private static Dictionary<int, string> LoadSahItemMap()
    {
        try { return SahImport.LoadItemMap(AppPaths.ActiveSahItemMap); }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
        {
            FileLog.Write("WARN", $"SAH item table unreadable: {ex.Message}");
            return new();
        }
    }

    private async Task ImportSahFolderAsync()
    {
        var dialog = new OpenFolderDialog { Title = "Choose a folder of SCUM Admin Helper exports" };
        if (dialog.ShowDialog() != true) return;
        var map = LoadSahItemMap();
        var result = await Task.Run(() => SahImport.ImportFolder(dialog.FolderName, map));
        ApplyImport(result);
    }

    private async Task ImportSahFilesAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose SCUM Admin Helper exports",
            Filter = "SAH exports (*.json;*.txt;*.zip)|*.json;*.txt;*.zip|All files (*.*)|*.*",
            Multiselect = true,
        };
        if (dialog.ShowDialog() != true) return;
        var map = LoadSahItemMap();
        var result = await Task.Run(() => SahImport.ImportFiles(dialog.FileNames, map));
        ApplyImport(result);
    }

    private void ApplyImport(SahImport.Result result)
    {
        // Re-importing the same file replaces its kits instead of duplicating them.
        var sources = result.Kits.Select(k => (k.Source, k.Group)).ToHashSet();
        foreach (var stale in Kits.Where(k => k.Source.Length > 0 && sources.Contains((k.Source, k.Group))).ToList())
            Kits.Remove(stale);
        foreach (var kit in result.Kits) Kits.Add(kit);

        if (result.Players.Count > 0) { SahImport.MergePlayers(Players, result.Players); RefreshPlayersView(); }

        RebuildItemCatalog();
        foreach (var w in result.Warnings) FileLog.Write("IMPORT", w);
        Status = "Imported " + result.Summary
            + (result.Warnings.Count > 0 ? $" {result.Warnings.Count} warning(s) in the log." : "")
            + (result.Kits.Any(k => k.UnresolvedCount > 0) && LoadSahItemMap().Count == 0
                ? " No SAH item table found, so pack items stay as ids until one is added." : "");
        Save();
    }

    public void KitItemsChanged()
    {
        // Drop rows the user added but left without a code (imported rows keep their SAH id to resolve later).
        if (SelectedKit?.Items.RemoveAll(i => string.IsNullOrWhiteSpace(i.Code) && i.SahId == null) > 0)
            Raise(nameof(SelectedKitItems));
        RefreshKitsView();   // keep the kit list's scroll position
        MarkKitDirty();
    }

    private void ResolveKits()
    {
        var n = SahImport.Resolve(Kits, LoadSahItemMap());
        RefreshKitItems();
        Status = $"Resolved {n} item(s); {Kits.Sum(k => k.UnresolvedCount)} still unresolved.";
        Save();
        MarkKitsSaved();   // resolve writes to disk, so the kits are clean
    }

    private List<string>? KitLines(Kit kit, out int skipped)
    {
        skipped = 0;
        var def = _catalog.Find("spawn-item");
        if (def == null) { Status = "The command catalog has no 'spawn-item' entry."; return null; }

        // A user-edited catalog from before StackCount support would silently drop stack sizes.
        if ((kit.FillMagazines || kit.Items.Any(i => i.StackFull || i.StackCount > 0)) && !def.Params.Any(p => p.Name == "stack"))
        {
            Status = "This kit uses StackCount, but your 'spawn-item' catalog entry has no {stack} parameter. "
                   + "Add  [ StackCount {stack}]  to its template (Settings → Edit command catalog).";
            return null;
        }

        string? error = null;
        var lines = SahImport.KitLines(kit, (code, amount, stack) =>
        {
            var r = TemplateRenderer.Render(def, new Dictionary<string, string?>
            {
                ["item"] = code,
                ["amount"] = amount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["stack"] = stack?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            });
            if (!r.Ok) error ??= $"{kit.Name}: {code}: {string.Join("  ", r.Errors)}";
            return r.Text;
        }, Settings.MaxSpawnPerCommand, Settings.FullStackCount, out skipped, ItemCatalog.MagazineMatcher(Settings.MagazinePattern));
        if (error != null) { Status = error; return null; }
        return lines;
    }

    private async Task SpawnKitAsync()
    {
        var kit = SelectedKit!;
        var lines = KitLines(kit, out var skipped);
        if (lines == null) return;
        if (lines.Count == 0) { Status = "This kit has nothing to send."; return; }
        var note = skipped > 0 ? $"\n\n{skipped} unresolved item(s) will be skipped." : "";
        if (!_confirm($"Spawn kit '{kit.Label}'? This sends {lines.Count} command(s).{note}")) return;
        await ExecuteAsync(lines);
    }

    private void KitToMacro()
    {
        var kit = SelectedKit!;
        var lines = KitLines(kit, out var skipped);
        if (lines == null) return;
        var header = $"// From kit '{kit.Label}'" + (kit.Source.Length > 0 ? $" ({kit.Source})" : "")
                     + (skipped > 0 ? $"\n// {skipped} unresolved SAH item(s) left out" : "");
        var macro = new MacroViewModel(new Macro { Name = kit.Name, Script = header + "\n" + string.Join("\n", lines) });
        Macros.Add(macro);
        SelectedMacro = macro;
        Save();
        Status = $"Created macro '{kit.Name}'. Find it on the Macros tab.";
    }
}
