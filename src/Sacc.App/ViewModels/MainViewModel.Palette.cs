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
        list.Add(new(PaletteKind.Nav, "nav:Settings", "Settings", "Open Settings", "options preferences view"));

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
