using System.Collections.ObjectModel;
using System.Windows.Input;
using Sacc.App.Infrastructure;
using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.App.ViewModels;

/// <summary>
/// The Ctrl+K command palette: one keyboard-first box to jump to a view, open a catalog command for review
/// (never auto-sent), or fly the map to a saved location. Entries are rebuilt each open from the live catalog,
/// bookmarks and the available views; ranking is the pure <see cref="PaletteIndex"/>. Recents persist in Settings.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The window maps these targets ("Map", "Kits", …) to its tabs; keeps nav out of the view-model.</summary>
    public event Action<string>? NavigateRequested;
    /// <summary>Deep-link into a sub-panel: (view, panel) e.g. ("Map","Fishing"). The window un-collapses the
    /// hosting panel and selects the inner tab. Always preceded by a <see cref="NavigateRequested"/> for the view.</summary>
    public event Action<string, string>? PanelRequested;
    /// <summary>Raised when the palette opens/closes so the window can focus the search box.</summary>
    public event Action<bool>? PaletteToggled;

    public ObservableCollection<PaletteEntry> PaletteResults { get; } = new();

    private List<PaletteEntry> _paletteEntries = new();

    private bool _paletteOpen;
    public bool PaletteOpen
    {
        get => _paletteOpen;
        set { if (Set(ref _paletteOpen, value)) PaletteToggled?.Invoke(value); }
    }

    private string _paletteQuery = "";
    public string PaletteQuery
    {
        get => _paletteQuery;
        set { if (Set(ref _paletteQuery, value ?? "")) RefreshPalette(); }
    }

    private int _paletteSelected = -1;
    public int PaletteSelectedIndex { get => _paletteSelected; set => Set(ref _paletteSelected, value); }

    private ICommand? _openPalette;
    public ICommand OpenPaletteCommand => _openPalette ??= new RelayCommand(OpenPalette);

    private ICommand? _closePalette;
    public ICommand ClosePaletteCommand => _closePalette ??= new RelayCommand(() => PaletteOpen = false);

    private void OpenPalette()
    {
        _paletteEntries = BuildPaletteEntries();
        _paletteQuery = "";
        Raise(nameof(PaletteQuery));
        RefreshPalette();
        PaletteOpen = true;
    }

    private void RefreshPalette()
    {
        var hits = PaletteIndex.Search(_paletteEntries, PaletteQuery, Settings.PaletteRecents);
        PaletteResults.Clear();
        foreach (var h in hits) PaletteResults.Add(h);
        PaletteSelectedIndex = PaletteResults.Count > 0 ? 0 : -1;
    }

    private List<PaletteEntry> BuildPaletteEntries()
    {
        var list = new List<PaletteEntry>
        {
            new(PaletteKind.Nav, "nav:Map", "Map", "Go to the map", "home navigate view"),
        };
        // Admin-only views (hidden in player mode, so don't offer to navigate to them).
        if (IsAdminEdition)
        {
            list.Add(new(PaletteKind.Nav, "nav:Kits", "Kits", "Open the Kits tab", "loadout view"));
            list.Add(new(PaletteKind.Nav, "nav:Spawner", "Spawner", "Open the Spawner tab", "items vehicles containers view"));
            list.Add(new(PaletteKind.Nav, "nav:Missions", "Missions", "Open the Missions tab", "events view"));
            list.Add(new(PaletteKind.Nav, "nav:Macros", "Macros", "Open the Macros tab", "scripts view"));
            list.Add(new(PaletteKind.Nav, "nav:Console", "Console", "Open the Console tab", "commands send view"));
            list.Add(new(PaletteKind.Nav, "nav:Log", "Log", "Open the Log tab", "view"));
        }
        list.Add(new(PaletteKind.Nav, "nav:TacHUD", "TacHUD", "Open the TacHUD tab", "minimap overlay range rings flight units hotkeys view"));
        list.Add(new(PaletteKind.Nav, "nav:Settings", "Settings", "Open Settings", "options preferences view"));
        list.Add(new(PaletteKind.Nav, "nav:FishingGuidebook", "Fishing Guidebook", "Open the Fishing Guidebook window (what's biting, with its own map)",
            "fishing fish spots rod guide guidebook map"));

        // Sub-panels: deep-link straight to the functionality inside a view (the tab within the tab).
        // Titled by the exact tab header so an exact-title query (e.g. "fishing") ranks it first; gated to
        // match the view's own visibility so we never offer a hidden panel.
        //   Map's left tool tabs (available in both editions unless individually gated):
        list.Add(new(PaletteKind.Panel, "panel:Map/Layers", "Layers", "Map panel", "map layers overlays show hide"));
        list.Add(new(PaletteKind.Panel, "panel:Map/Locations", "Locations", "Map panel", "map locations bookmarks saved places"));
        list.Add(new(PaletteKind.Panel, "panel:Map/Watch", "Watch", "Map panel", "map watch impersonation ledger pnut"));
        if (IsAdminEdition)
            list.Add(new(PaletteKind.Panel, "panel:Map/GM spawn", "GM spawn", "Map panel", "map gm spawn teleport god"));
        if (IsDevMode)
            list.Add(new(PaletteKind.Panel, "panel:Map/Water", "Water", "Map panel", "map water edit rivers"));
        //   Map's right bar + the admin-only views, all gated to admin:
        if (IsAdminEdition)
        {
            list.Add(new(PaletteKind.Panel, "panel:Map/Players", "Players", "Map panel", "map players online who connected"));
            list.Add(new(PaletteKind.Panel, "panel:Map/Vehicles", "Vehicles", "Map panel", "map vehicles cars list"));
            list.Add(new(PaletteKind.Panel, "panel:Spawner/Items", "Items", "Spawner panel", "spawner items spawn give"));
            list.Add(new(PaletteKind.Panel, "panel:Spawner/Vehicles", "Vehicles", "Spawner panel", "spawner vehicles cars spawn"));
            list.Add(new(PaletteKind.Panel, "panel:Spawner/Containers", "Containers", "Spawner panel", "spawner containers crates"));
            list.Add(new(PaletteKind.Panel, "panel:Missions/Plan", "Plan", "Missions panel", "missions plan design objectives"));
            list.Add(new(PaletteKind.Panel, "panel:Missions/Run", "Run", "Missions panel", "missions run execute start"));
        }

        // Catalog commands (admin only: player mode can't send). Opens the Console builder for review, never sends.
        if (IsAdminEdition)
            foreach (var c in _catalog.Commands)
                list.Add(new(PaletteKind.Command, "cmd:" + c.Id, c.Name,
                             c.Dangerous ? "Command · dangerous" : "Command",
                             c.Category + " " + c.Description + (c.Dangerous ? " dangerous" : "")));

        // Saved locations (bookmarks) — a navigation aid in both modes.
        for (var i = 0; i < Bookmarks.Count; i++)
        {
            var b = Bookmarks[i];
            list.Add(new(PaletteKind.Location, "loc:" + i,
                         string.IsNullOrWhiteSpace(b.Name) ? "(unnamed location)" : b.Name,
                         "Location", b.Notes));
        }
        return list;
    }

    /// <summary>Activate a row: navigate, open a command for review (never auto-send), or fly to a location.</summary>
    public void ActivatePalette(PaletteEntry? entry)
    {
        if (entry is null) return;
        PaletteOpen = false;
        PushPaletteRecent(entry.Id);

        switch (entry.Kind)
        {
            case PaletteKind.Nav:
                NavigateRequested?.Invoke(entry.Id["nav:".Length..]);
                break;
            case PaletteKind.Command:
                if (_catalog.Find(entry.Id["cmd:".Length..]) is { } cmd)
                {
                    NavigateRequested?.Invoke("Console");
                    SearchText = cmd.Name;   // filter the console list to it
                    SelectedCommand = cmd;   // open its parameter builder — the user reviews and sends
                }
                break;
            case PaletteKind.Location:
                if (int.TryParse(entry.Id["loc:".Length..], out var i) && i >= 0 && i < Bookmarks.Count)
                {
                    var b = Bookmarks[i];
                    NavigateRequested?.Invoke("Map");
                    MapGoRequested?.Invoke(new Vec3(b.X, b.Y, b.Z), 5);
                }
                break;
            case PaletteKind.Panel:
                var target = entry.Id["panel:".Length..];      // "<view>/<panel>"
                var slash = target.IndexOf('/');
                if (slash > 0)
                {
                    var view = target[..slash];
                    var panel = target[(slash + 1)..];
                    NavigateRequested?.Invoke(view);           // switch to the hosting view first
                    PanelRequested?.Invoke(view, panel);       // then reveal + select the inner panel
                }
                break;
        }
    }

    public void ActivateSelectedPalette()
    {
        if (PaletteSelectedIndex >= 0 && PaletteSelectedIndex < PaletteResults.Count)
            ActivatePalette(PaletteResults[PaletteSelectedIndex]);
    }

    /// <summary>Move the highlighted row by <paramref name="delta"/>, wrapping at the ends (for Up/Down keys).</summary>
    public void MovePaletteSelection(int delta)
    {
        var n = PaletteResults.Count;
        if (n == 0) return;
        PaletteSelectedIndex = ((PaletteSelectedIndex + delta) % n + n) % n;
    }

    private void PushPaletteRecent(string id)
    {
        var r = Settings.PaletteRecents;
        r.RemoveAll(x => x == id);
        r.Insert(0, id);
        if (r.Count > 8) r.RemoveRange(8, r.Count - 8);
        Save();
    }
}
