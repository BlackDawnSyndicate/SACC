using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Sacc.App.Game;
using Sacc.App.Infrastructure;
using Sacc.Core;
using Sacc.Core.Model;
using InputMode = Sacc.Core.Model.InputMode;

namespace Sacc.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly GameLink _game = new();
    private readonly Profile _profile;
    private readonly Func<string, bool> _confirm;
    private readonly Func<string, (bool Confirmed, bool DontAskAgain)> _confirmDontShowAgain;
    private readonly Func<IntPtr> _ownWindow;
    private readonly DispatcherTimer _probeTimer;
    private CancellationTokenSource? _cts;
    private CommandCatalog _catalog = new();

    public MainViewModel(Func<string, bool> confirm, Func<string, SaveChoice> confirmSave, Func<IntPtr> ownWindow,
        Func<string, (bool Confirmed, bool DontAskAgain)>? confirmDontShowAgain = null)
    {
        _confirm = confirm;
        _confirmSave = confirmSave;
        _ownWindow = ownWindow;
        _confirmDontShowAgain = confirmDontShowAgain ?? (msg => (confirm(msg), false));
        _profile = LoadProfile();
        if (AppPaths.IsPlayerEdition) _profile.Settings.PlayerMode = true;   // --player / SACC_PLAYER forces player mode on at startup
        PnutServerList.MigrateFromFlat(_profile.Settings);   // a connection typed before saved servers becomes one saved server
        InitPnutServers();

        Players = new(_profile.Players);
        Flags = new(_profile.Flags);
        // A separate view: the Map tab binds Players directly and must stay unfiltered.
        PlayersView = new ListCollectionView(Players) { Filter = o => PlayerVisible((PlayerRecord)o) };
        Bookmarks = new(_profile.Bookmarks);
        Macros = new(_profile.Macros.Select(m => new MacroViewModel(m)));
        if (Macros.Count == 0) Macros.Add(new MacroViewModel(SampleMacro));
        FavoriteItems = new(_profile.FavoriteItems);
        FavoriteVehicles = new(_profile.FavoriteVehicles);
        History = new(_profile.History);
        InitIntel();          // load the observation historian + register feeds before anything records into it
        InitKits();
        InitContainers();
        InitTracking();
        InitVehicles();
        InitMissions();
        InitMapLayers();
        RebuildMapLayers();   // seed from saved settings; reconciled again once the map's type list loads
        RebuildItemCatalog();
        InitSharing();

        CommandsView = new ListCollectionView(new List<CommandDef>());
        LoadCatalog();

        SendCommand = new AsyncCommand(SendSelectedAsync, () => SelectedCommand != null);
        CopyCommand = new RelayCommand(() => { if (BuildPreview() is { Ok: true } r) GameLink.SetClipboardText(r.Text); }, () => SelectedCommand != null);
        SendFreeformCommand = new AsyncCommand(SendFreeformAsync);
        StopCommand = new RelayCommand(() => _cts?.Cancel(), () => IsBusy);

        RefreshPlayersCommand = new AsyncCommand(RefreshPlayersAsync);
        PastePlayersCommand = new RelayCommand(PastePlayers);
        ClearPlayersCommand = new RelayCommand(() => { Players.Clear(); _profile.PlayersListedAt = null; RefreshPlayersView(); Save(); });
        PlayerActionCommand = new AsyncCommand(PlayerActionAsync, _ => SelectedPlayer != null);
        UsePlayerAsTargetCommand = new RelayCommand(() => { BookmarkTarget = MacroTarget = SelectedPlayer?.SteamId ?? ""; }, () => SelectedPlayer != null);
        MarkTeleportDestCommand = new RelayCommand(() => TeleportDest = SelectedPlayer, () => SelectedPlayer != null);
        MovePlayerToDestCommand = new AsyncCommand(MovePlayerToDestAsync, () => SelectedPlayer != null && TeleportDest != null);

        AddBookmarkCommand = new RelayCommand(() => { Bookmarks.Add(new Bookmark { Name = "New location" }); Save(); });
        TeleportBookmarkCommand = new AsyncCommand(TeleportBookmarkAsync, () => SelectedBookmark != null);
        CaptureLocationCommand = new AsyncCommand(CaptureLocationAsync);

        NewMacroCommand = new RelayCommand(() => { var m = new MacroViewModel(new Macro()); Macros.Add(m); SelectedMacro = m; });
        DeleteMacroCommand = new RelayCommand(() => { if (SelectedMacro != null && _confirm($"Delete macro '{SelectedMacro.Name}'?")) { Macros.Remove(SelectedMacro); Save(); } }, () => SelectedMacro != null);
        CheckMacroCommand = new RelayCommand(() => ReportMacro(ParseMacro()), () => SelectedMacro != null);
        RunMacroCommand = new AsyncCommand(RunMacroAsync, () => SelectedMacro != null);

        SpawnItemCommand = new AsyncCommand(o => RunCatalogAsync("spawn-item", new()
        {
            ["item"] = o as string ?? ItemCode,
            ["amount"] = ItemAmount,
            ["stack"] = SpawnerStack(o as string ?? ItemCode),
        }));
        SpawnVehicleCommand = new AsyncCommand(o => RunCatalogAsync("spawn-vehicle", new() { ["vehicle"] = o as string ?? VehicleCode }));
        ListItemsCommand = new AsyncCommand(() => RunCatalogAsync("list-items", new() { ["filter"] = ItemCode }));
        AddFavoriteItemCommand = new RelayCommand(() => { ToggleFavorite(FavoriteItems, SelectedItemMatch ?? ItemCode); Raise(nameof(FavoriteItemLabel)); });
        RemoveFavoriteItemCommand = new RelayCommand(o => { if (o is string s) { FavoriteItems.Remove(s); RebuildItemCatalog(); Save(); } });
        AddFavoriteVehicleCommand = new RelayCommand(() => { ToggleFavorite(FavoriteVehicles, VehicleCode); Raise(nameof(FavoriteVehicleLabel)); });
        RemoveFavoriteVehicleCommand = new RelayCommand(o => { if (o is string s) { FavoriteVehicles.Remove(s); RebuildItemCatalog(); Save(); } });

        ResendCommand = new AsyncCommand(o => o is HistoryEntry h ? ExecuteAsync(new[] { h.Text }) : Task.CompletedTask);
        ToFreeformCommand = new RelayCommand(o => { if (o is HistoryEntry h) FreeformText = h.Text; NavigateRequested?.Invoke("Console"); });
        ClearHistoryCommand = new RelayCommand(() => { History.Clear(); Save(); });

        SaveSettingsCommand = new RelayCommand(() => { Save(); Status = "Settings saved."; });
        ReloadCatalogCommand = new RelayCommand(LoadCatalog);
        EditCatalogCommand = new RelayCommand(EditCatalog);
        OpenDataFolderCommand = new RelayCommand(() => { Directory.CreateDirectory(AppPaths.Root); Process.Start(new ProcessStartInfo(AppPaths.Root) { UseShellExecute = true }); });
        RelaunchAsAdminCommand = new RelayCommand(RelaunchAsAdmin, () => !GameLink.SelfElevated);

        _probeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _probeTimer.Tick += (_, _) => ProbeGame();
        _probeTimer.Start();
        ProbeGame();
    }

    private static readonly Macro SampleMacro = new()
    {
        Name = "Storm night (sample)",
        Script = "// One admin command per line. 'wait <ms>' pauses. {player} = target box, {me} = your SteamID.\n" +
                 "#Announce A storm is rolling in. Find shelter.\nwait 3000\n#SetTime 22\nwait 500\n#SetWeather 1",
    };

    // ---------------------------------------------------------------- state

    public Settings Settings => _profile.Settings;
    public ObservableCollection<PlayerRecord> Players { get; }
    public ObservableCollection<FlagRecord> Flags { get; }
    public ObservableCollection<Bookmark> Bookmarks { get; }
    public ObservableCollection<MacroViewModel> Macros { get; }
    public ObservableCollection<string> FavoriteItems { get; }
    public ObservableCollection<string> FavoriteVehicles { get; }
    public ObservableCollection<HistoryEntry> History { get; }
    public ObservableCollection<ParamFieldViewModel> Fields { get; } = new();
    public ListCollectionView CommandsView { get; private set; }

    /// <summary>Player edition (PNUT-SACC): hide every admin tool and run as a navigation-only app. A persisted, live
    /// toggle (the header "PNUT" checkbox); the --player launch flag just forces it on at startup.</summary>
    public bool IsPlayerEdition
    {
        get => Settings.PlayerMode;
        set
        {
            if (Settings.PlayerMode == value) return;
            Settings.PlayerMode = value;
            Raise();
            Raise(nameof(IsAdminEdition));
            Raise(nameof(EditionName));
            Raise(nameof(EditionTagline));
            Raise(nameof(AppTitle));
            PlayerModeChanged?.Invoke(value);
            Save();
        }
    }
    /// <summary>Inverse of <see cref="IsPlayerEdition"/>, for gating admin-only UI to Visible only outside player mode.</summary>
    public bool IsAdminEdition => !Settings.PlayerMode;
    /// <summary>Raised when player mode is toggled at runtime, so the window can reclaim/restore the admin layout columns.</summary>
    public event Action<bool>? PlayerModeChanged;
    public string EditionName => Settings.PlayerMode ? "PNUT-SACC" : "SACC";
    public string EditionTagline => Settings.PlayerMode ? "Personal Navigation & Update Tracker" : "SCUM Admin Command Console";

    public string AppTitle => $"{EditionName} — {EditionTagline} {typeof(MainViewModel).Assembly.GetName().Version?.ToString(3)}";
    public bool SelfElevated => GameLink.SelfElevated;

    private string _status = "Ready.";
    public string Status { get => _status; set => Set(ref _status, value); }

    private string _gameStatus = "";
    public string GameStatusText { get => _gameStatus; private set => Set(ref _gameStatus, value); }

    private bool _gameOk;
    public bool GameOk { get => _gameOk; private set => Set(ref _gameOk, value); }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }

    public bool DryRun
    {
        get => Settings.DryRun;
        set { Settings.DryRun = value; Raise(); Save(); }
    }

    /// <summary>Header Settings menu: developer settings switch. On shows the Developer Options button.</summary>
    public bool ShowDeveloperOptions
    {
        get => Settings.ShowDeveloperOptions;
        set { Settings.ShowDeveloperOptions = value; Raise(); Save(); }
    }

    /// <summary>Developer Options → Input mode. Typed is the default; Paste puts the line on the clipboard and presses Ctrl+V.</summary>
    public bool InputModeTyped
    {
        get => Settings.InputMode == InputMode.Type;
        set { if (value) SetInputMode(InputMode.Type); }
    }

    public bool InputModePaste
    {
        get => Settings.InputMode == InputMode.Paste;
        set { if (value) SetInputMode(InputMode.Paste); }
    }

    private void SetInputMode(InputMode mode)
    {
        Settings.InputMode = mode;
        Raise(nameof(InputModeTyped));
        Raise(nameof(InputModePaste));
        Save();
    }

    public bool AlwaysOnTop
    {
        get => Settings.AlwaysOnTop;
        set { Settings.AlwaysOnTop = value; Raise(); Save(); }
    }

    // ---- position minimap (driven by SCUM's Ctrl+C coordinate copies; the main window owns the overlay)

    /// <summary>Raised when a minimap setting changes, so the window owner can show/hide/reconfigure the overlay.</summary>
    public event Action? MinimapChanged;

    public IEnumerable<MinimapMode> MinimapModes => Enum.GetValues<MinimapMode>();

    public bool MinimapEnabled
    {
        get => Settings.MinimapEnabled;
        set { Settings.MinimapEnabled = value; Raise(); Save(); MinimapChanged?.Invoke(); }
    }

    public MinimapMode MinimapMode
    {
        get => Settings.MinimapMode;
        set { Settings.MinimapMode = value; Raise(); Save(); MinimapChanged?.Invoke(); }
    }

    public double MinimapZoom
    {
        get => Settings.MinimapZoom;
        set { Settings.MinimapZoom = Math.Clamp(value, 0, 8); Raise(); Save(); }
    }

    public double MinimapFadeSeconds
    {
        get => Settings.MinimapFadeSeconds;
        set { Settings.MinimapFadeSeconds = Math.Max(1, value); Raise(); Save(); }
    }

    public bool MinimapRotate
    {
        get => Settings.MinimapRotate;
        set { Settings.MinimapRotate = value; Raise(); Save(); MinimapChanged?.Invoke(); }
    }

    public bool MinimapAutoCopy
    {
        get => Settings.MinimapAutoCopy;
        set { Settings.MinimapAutoCopy = value; Raise(); Save(); MinimapChanged?.Invoke(); }
    }

    public double MinimapAutoCopySeconds
    {
        get => Settings.MinimapAutoCopySeconds;
        set { Settings.MinimapAutoCopySeconds = Math.Max(1, value); Raise(); Save(); MinimapChanged?.Invoke(); }
    }

    public bool FlightMode
    {
        get => Settings.FlightMode;
        set { Settings.FlightMode = value; Raise(); Save(); MinimapChanged?.Invoke(); }
    }

    /// <summary>Attitude source: false = Camera (real view rotator, exact in first-person), true = estimate from motion
    /// (flight-path pitch, bank from turn rate, course heading — works in any view but approximate).</summary>
    public bool FlightAttitudeFromMotion
    {
        get => Settings.FlightAttitudeFromMotion;
        set { Settings.FlightAttitudeFromMotion = value; Raise(); Save(); MinimapChanged?.Invoke(); }
    }

    /// <summary>Raised when a global-hotkey binding changes, so the window owner re-registers the system hotkeys.</summary>
    public event Action? HotkeysChanged;

    /// <summary>Global hotkey that toggles flight mode (canonical <see cref="Sacc.Core.Hotkey"/> string; empty = unbound).</summary>
    public string HotkeyFlightMode
    {
        get => Settings.HotkeyFlightMode;
        set { Settings.HotkeyFlightMode = value ?? ""; Raise(); Save(); HotkeysChanged?.Invoke(); }
    }

    /// <summary>Global hotkey that toggles auto Ctrl+C position updating (empty = unbound).</summary>
    public string HotkeyAutoCopy
    {
        get => Settings.HotkeyAutoCopy;
        set { Settings.HotkeyAutoCopy = value ?? ""; Raise(); Save(); HotkeysChanged?.Invoke(); }
    }

    /// <summary>Global hotkey that zooms the minimap in one level (empty = unbound).</summary>
    public string HotkeyZoomIn
    {
        get => Settings.HotkeyZoomIn;
        set { Settings.HotkeyZoomIn = value ?? ""; Raise(); Save(); HotkeysChanged?.Invoke(); }
    }

    /// <summary>Global hotkey that zooms the minimap out one level (empty = unbound).</summary>
    public string HotkeyZoomOut
    {
        get => Settings.HotkeyZoomOut;
        set { Settings.HotkeyZoomOut = value ?? ""; Raise(); Save(); HotkeysChanged?.Invoke(); }
    }

    /// <summary>Global hotkey that toggles the God-mode cheat (empty = unbound).</summary>
    public string HotkeyGodMode
    {
        get => Settings.HotkeyGodMode;
        set { Settings.HotkeyGodMode = value ?? ""; Raise(); Save(); HotkeysChanged?.Invoke(); }
    }

    /// <summary>Global hotkey that toggles the Invincible (immortality) cheat (empty = unbound).</summary>
    public string HotkeyImmortality
    {
        get => Settings.HotkeyImmortality;
        set { Settings.HotkeyImmortality = value ?? ""; Raise(); Save(); HotkeysChanged?.Invoke(); }
    }

    /// <summary>Global hotkey that toggles the Infinite-ammo cheat (empty = unbound).</summary>
    public string HotkeyInfiniteAmmo
    {
        get => Settings.HotkeyInfiniteAmmo;
        set { Settings.HotkeyInfiniteAmmo = value ?? ""; Raise(); Save(); HotkeysChanged?.Invoke(); }
    }

    // Admin self-cheat toggles. SACC can't read the game's actual state, so these track only the last value we sent;
    // the game resets them on relog, so they start off each launch (not persisted) and the user re-toggles as needed.
    private bool _godMode;
    /// <summary>God-mode cheat on/off. Setting it sends #SetGodMode true/false to the game.</summary>
    public bool GodMode { get => _godMode; set { if (Set(ref _godMode, value)) _ = SendAdminToggleAsync("god-mode", value); } }

    private bool _immortality;
    /// <summary>Invincible/immortality cheat on/off. Setting it sends #SetImmortality true/false.</summary>
    public bool Immortality { get => _immortality; set { if (Set(ref _immortality, value)) _ = SendAdminToggleAsync("immortality", value); } }

    private bool _infiniteAmmo;
    /// <summary>Infinite-ammo cheat on/off. Setting it sends #SetInfiniteAmmo true/false.</summary>
    public bool InfiniteAmmo { get => _infiniteAmmo; set { if (Set(ref _infiniteAmmo, value)) _ = SendAdminToggleAsync("infinite-ammo", value); } }

    // Fire a self-targeting admin toggle. 'enabled' is the Bool param shared by god-mode / immortality / infinite-ammo.
    private Task SendAdminToggleAsync(string id, bool on) =>
        RunCatalogAsync(id, new() { ["enabled"] = on ? "true" : "false" });

    private string _hotkeyStatus = "";
    /// <summary>A note about hotkey registration (e.g. a combo another app already owns); empty when all bindings took.</summary>
    public string HotkeyStatus
    {
        get => _hotkeyStatus;
        set { _hotkeyStatus = value; Raise(); }
    }

    public double FlightTerrainWarnAglM
    {
        get => Settings.FlightTerrainWarnAglM;
        set { Settings.FlightTerrainWarnAglM = Math.Max(0, value); Raise(); Raise(nameof(FlightTerrainWarnAglFt)); Save(); }
    }

    /// <summary>The terrain-warning height in feet (aviation units), for the settings UI. Stored internally in metres
    /// so the profile key never changes units; whole-foot display avoids a long converted decimal in the text box.</summary>
    public double FlightTerrainWarnAglFt
    {
        get => Math.Round(Sacc.Core.Units.ToFeet(Settings.FlightTerrainWarnAglM));
        set { Settings.FlightTerrainWarnAglM = Math.Max(0, Sacc.Core.Units.FeetToMetres(value)); Raise(); Raise(nameof(FlightTerrainWarnAglM)); Save(); }
    }

    /// <summary>Predictive terrain warning look-ahead, in seconds: how far ahead along the flight path the ground is checked.
    /// Clamped to 1–60 s so a typo can't turn the check off or make it crawl.</summary>
    public double FlightLookaheadS
    {
        get => Settings.FlightLookaheadS;
        set { Settings.FlightLookaheadS = Math.Clamp(value, 1, 60); Raise(); Save(); }
    }

    /// <summary>Predictive terrain warning clearance in feet (aviation units): the flight path must keep this height above
    /// the ground. Stored in metres; clamped to 0–1000 ft.</summary>
    public double FlightClearanceFt
    {
        get => Math.Round(Sacc.Core.Units.ToFeet(Settings.FlightClearanceM));
        set { Settings.FlightClearanceM = Math.Clamp(Sacc.Core.Units.FeetToMetres(value), 0, Sacc.Core.Units.FeetToMetres(1000)); Raise(); Raise(nameof(FlightClearanceM)); Save(); }
    }

    public double FlightClearanceM => Settings.FlightClearanceM;

    public double FlightStallSpeedKmh
    {
        get => Settings.FlightStallSpeedKmh;
        set { Settings.FlightStallSpeedKmh = Math.Max(0, value); Raise(); Save(); }
    }

    public double FlightSinkRateWarnFpm
    {
        get => Settings.FlightSinkRateWarnFpm;
        set { Settings.FlightSinkRateWarnFpm = Math.Max(0, value); Raise(); Save(); }
    }

    /// <summary>The landing-inhibit height in feet (aviation units), for the settings UI. Stored internally in metres
    /// so the profile key never changes units; whole-foot display avoids a long converted decimal in the text box.</summary>
    public double FlightLandingInhibitAglFt
    {
        get => Math.Round(Sacc.Core.Units.ToFeet(Settings.FlightLandingInhibitAglM));
        set { Settings.FlightLandingInhibitAglM = Math.Max(0, Sacc.Core.Units.FeetToMetres(value)); Raise(); Raise(nameof(FlightLandingInhibitAglM)); Save(); }
    }

    public double FlightLandingInhibitAglM => Settings.FlightLandingInhibitAglM;

    public bool FlightAudioEnabled
    {
        get => Settings.FlightAudioEnabled;
        set { Settings.FlightAudioEnabled = value; Raise(); Save(); MinimapChanged?.Invoke(); }
    }

    public bool FlightTerrainAudio
    {
        get => Settings.FlightTerrainAudio;
        set { Settings.FlightTerrainAudio = value; Raise(); Save(); MinimapChanged?.Invoke(); }
    }

    public bool FlightAltitudeAudio
    {
        get => Settings.FlightAltitudeAudio;
        set { Settings.FlightAltitudeAudio = value; Raise(); Save(); MinimapChanged?.Invoke(); }
    }

    public bool FlightSinkRateAudio
    {
        get => Settings.FlightSinkRateAudio;
        set { Settings.FlightSinkRateAudio = value; Raise(); Save(); MinimapChanged?.Invoke(); }
    }

    public bool FlightStallAudio
    {
        get => Settings.FlightStallAudio;
        set { Settings.FlightStallAudio = value; Raise(); Save(); MinimapChanged?.Invoke(); }
    }

    // ---- minimap range rings

    public bool MinimapRangeRings
    {
        get => Settings.MinimapRangeRings;
        set { Settings.MinimapRangeRings = value; Raise(); RaiseRangeRing(); Save(); MinimapChanged?.Invoke(); }
    }

    public double MinimapRangeStepM
    {
        get => Settings.MinimapRangeStepM;
        set { Settings.MinimapRangeStepM = Math.Max(0, value); Raise(); RaiseRangeRing(); Save(); MinimapChanged?.Invoke(); }
    }

    /// <summary>false = rings out to an outer range; true = a fixed number of rings.</summary>
    public bool MinimapRangeByCount
    {
        get => Settings.MinimapRangeByCount;
        set { Settings.MinimapRangeByCount = value; Raise(); RaiseRangeRing(); Save(); MinimapChanged?.Invoke(); }
    }

    public double MinimapRangeOuterM
    {
        get => Settings.MinimapRangeOuterM;
        set { Settings.MinimapRangeOuterM = Math.Max(0, value); Raise(); RaiseRangeRing(); Save(); MinimapChanged?.Invoke(); }
    }

    public int MinimapRangeCount
    {
        get => Settings.MinimapRangeCount;
        set { Settings.MinimapRangeCount = Math.Max(0, value); Raise(); RaiseRangeRing(); Save(); MinimapChanged?.Invoke(); }
    }

    /// <summary>How many rings the current plan asks for (before the <see cref="Sacc.Core.RangeRings.MaxRings"/> cap).</summary>
    private int RequestedRingCount => MinimapRangeByCount
        ? Math.Max(0, MinimapRangeCount)
        : Sacc.Core.RangeRings.CountForRange(MinimapRangeStepM, MinimapRangeOuterM);

    /// <summary>The ring radii in world units (cm) for the minimap, capped at the max and innermost first.</summary>
    public IReadOnlyList<double> MinimapRangeRingRadiiCm
    {
        get
        {
            var radii = Sacc.Core.RangeRings.Radii(MinimapRangeStepM, RequestedRingCount);
            var cm = new double[radii.Count];
            for (var i = 0; i < radii.Count; i++) cm[i] = radii[i] * 100.0;
            return cm;
        }
    }

    /// <summary>A warning when the plan asks for more than the cap (so the player is told), else empty.</summary>
    public string MinimapRangeRingWarning =>
        RequestedRingCount > Sacc.Core.RangeRings.MaxRings
            ? $"That's {RequestedRingCount} rings — capped at {Sacc.Core.RangeRings.MaxRings}. Widen the step or lower the {(MinimapRangeByCount ? "count" : "range")}."
            : "";

    /// <summary>A plain-language read-out of the current ring plan, for the settings panel.</summary>
    public string MinimapRangeRingSummary
    {
        get
        {
            if (!MinimapRangeRings) return "Range rings are off.";
            var n = Math.Min(RequestedRingCount, Sacc.Core.RangeRings.MaxRings);
            if (n <= 0) return "Set a step and a range (or count) above 0.";
            return $"{n} ring{(n == 1 ? "" : "s")} every {MinimapRangeStepM:0.#} m, out to {n * MinimapRangeStepM:0.#} m.";
        }
    }

    private void RaiseRangeRing()
    {
        Raise(nameof(MinimapRangeRingRadiiCm));
        Raise(nameof(MinimapRangeRingWarning));
        Raise(nameof(MinimapRangeRingSummary));
    }

    // ---- units

    public IEnumerable<HeightUnit> HeightUnits => Enum.GetValues<HeightUnit>();
    /// <summary>Units for height readouts (minimap AGL/MSL); re-applies the minimap so the readout updates at once.</summary>
    public HeightUnit HeightUnit
    {
        get => Settings.HeightUnit;
        set { Settings.HeightUnit = value; Raise(); Save(); MinimapChanged?.Invoke(); }
    }

    public IEnumerable<DistanceUnit> DistanceUnits => Enum.GetValues<DistanceUnit>();
    public DistanceUnit DistanceUnit
    {
        get => Settings.DistanceUnit;
        set { Settings.DistanceUnit = value; Raise(); Save(); }
    }

    /// <summary>Press SCUM's copy-location key in the game to copy the current position — but only when the game is focused, so SACC never steals focus.</summary>
    public void TryAutoCopyPosition()
    {
        if (!_game.IsGameForeground(Settings.ProcessName)) return;
        if (ResolveCopyChord() is { } chord)
            // SendCopyChord blocks up to ~80ms holding modifiers around the key tap; run it off the UI thread so the tick doesn't hitch.
            System.Threading.Tasks.Task.Run(() => GameLink.SendCopyChord(chord.ctrl, chord.shift, chord.alt, chord.vk));
    }

    // Copy-location chord resolved from SCUM's Input.ini (default Ctrl+C), cached and only re-read when the file changes.
    // Null means the bound key can't be synthesised (e.g. Pause); auto-refresh then presses nothing and the status says why.
    private (bool ctrl, bool shift, bool alt, int vk)? _copyChord = (true, false, false, GameLink.DefaultCopyVk);
    private long _copyChordStamp = -1;

    /// <summary>
    /// Which key SACC presses to make SCUM copy the player's location, read from the player's own keybind in Input.ini
    /// (default Ctrl+C). Cached and re-read only when the file's timestamp changes, so it's cheap to call every tick.
    /// Returns null — and says so — when the bind is a key SACC can't synthesise, so auto-refresh never presses the
    /// wrong key; manual presses of that key still work.
    /// </summary>
    private (bool ctrl, bool shift, bool alt, int vk)? ResolveCopyChord()
    {
        try
        {
            var path = AppPaths.ScumInputConfig;
            if (!File.Exists(path)) return _copyChord; // no file: keep the current chord (Ctrl+C until proven otherwise)
            var stamp = new FileInfo(path).LastWriteTimeUtc.Ticks;
            if (stamp == _copyChordStamp) return _copyChord; // unchanged since we last read it
            _copyChordStamp = stamp;

            var text = File.ReadAllText(path);
            if (!ScumInput.TryParseActionBinding(text, ScumInput.CopyLocationAction, out var b))
            {
                _copyChord = (true, false, false, GameLink.DefaultCopyVk);
                Status = "Couldn't find SCUM's copy-location keybind — using the default Ctrl+C.";
            }
            else if (GameLink.ScumKeyVk(b.Key) is int vk)
            {
                _copyChord = (b.Ctrl, b.Shift, b.Alt, vk);
                Status = $"Auto-copy uses SCUM's copy-location key: {DescribeChord(b.Ctrl, b.Shift, b.Alt, b.Key)}.";
            }
            else
            {
                // Bound to a key SACC can't synthesise (Pause, a mouse button, a gamepad input): press nothing, not the wrong key.
                _copyChord = null;
                Status = $"SCUM's copy-location is '{b.Key}', which SACC can't press automatically — manual presses still work. Click \"Autobind copy key\", or set a function/ScrollLock key in SCUM.";
            }
        }
        catch { /* unreadable Input.ini: keep the current chord */ }
        return _copyChord;
    }

    private static string DescribeChord(bool ctrl, bool shift, bool alt, string key)
    {
        var parts = new List<string>(4);
        if (ctrl) parts.Add("Ctrl");
        if (shift) parts.Add("Shift");
        if (alt) parts.Add("Alt");
        parts.Add(key);
        return string.Join("+", parts);
    }

    private ICommand? _autobind;
    /// <summary>First-time setup: pick a safe, unused key and write it into SCUM's Input.ini as the copy-location bind.</summary>
    public ICommand AutobindCopyKeyCommand => _autobind ??= new RelayCommand(AutobindCopyKey);

    private void AutobindCopyKey()
    {
        var path = AppPaths.ScumInputConfig;
        if (!File.Exists(path))
        {
            Status = $"Can't find SCUM's keybind file ({path}). Run SCUM once so it creates Input.ini, then try again.";
            return;
        }
        // SCUM rewrites Input.ini from memory when it exits, so editing it under a running game would be undone.
        if (_game.Probe(Settings.ProcessName).Found)
        {
            Status = "Close SCUM first — it rewrites Input.ini when it exits, which would undo the autobind. Then run Autobind and start SCUM.";
            return;
        }

        try
        {
            var (enc, text) = ReadIniPreservingEncoding(path);

            var key = ScumInput.ChooseCopyKey(text);
            if (key == null)
            {
                var top = ScumInput.SuggestedCopyKeys[0];
                Status = $"Autobind failed: [{top}] recommended, but that key is already bound in SCUM's controls. Please set an unused key in SCUM for location detection.";
                return;
            }

            var updated = ScumInput.WithCopyLocationBoundTo(text, key);
            File.Copy(path, path + ".sacc.bak", overwrite: true); // keep a restore point beside the original
            File.WriteAllText(path, updated, enc);

            _copyChordStamp = -1; // make the auto-copy resolver re-read Input.ini on its next tick
            Status = $"Autobind set SCUM's copy-location key to {key} (backup: Input.ini.sacc.bak). Restart SCUM for it to take effect — SACC will then use {key} automatically.";
        }
        catch (Exception ex)
        {
            Status = $"Autobind couldn't write Input.ini: {ex.Message}";
        }
    }

    /// <summary>Reads Input.ini and returns an encoding that writes the file back with the same BOM (or none).</summary>
    private static (System.Text.Encoding enc, string text) ReadIniPreservingEncoding(string path)
    {
        var raw = File.ReadAllBytes(path);
        if (raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF)
        {
            var utf8Bom = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            return (utf8Bom, utf8Bom.GetString(raw, 3, raw.Length - 3));
        }
        if (raw.Length >= 2 && raw[0] == 0xFF && raw[1] == 0xFE)
            return (System.Text.Encoding.Unicode, System.Text.Encoding.Unicode.GetString(raw, 2, raw.Length - 2));
        if (raw.Length >= 2 && raw[0] == 0xFE && raw[1] == 0xFF)
            return (System.Text.Encoding.BigEndianUnicode, System.Text.Encoding.BigEndianUnicode.GetString(raw, 2, raw.Length - 2));

        var utf8NoBom = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        return (utf8NoBom, utf8NoBom.GetString(raw));
    }

    private string _search = "";
    public string SearchText
    {
        get => _search;
        set { if (Set(ref _search, value)) CommandsView.Refresh(); }
    }

    private CommandDef? _selectedCommand;
    public CommandDef? SelectedCommand
    {
        get => _selectedCommand;
        set
        {
            if (!Set(ref _selectedCommand, value)) return;
            CommandManager.InvalidateRequerySuggested();
            Fields.Clear();
            if (value != null)
                foreach (var p in value.Params)
                    Fields.Add(new ParamFieldViewModel(p, UpdatePreview) { Value = DefaultFor(p) });
            UpdatePreview();
        }
    }

    private string _preview = "";
    public string Preview { get => _preview; private set => Set(ref _preview, value); }

    private string _previewProblem = "";
    public string PreviewProblem { get => _previewProblem; private set => Set(ref _previewProblem, value); }

    private string _freeform = "";
    public string FreeformText { get => _freeform; set => Set(ref _freeform, value); }

    private PlayerRecord? _selectedPlayer;
    public PlayerRecord? SelectedPlayer
    {
        get => _selectedPlayer;
        set
        {
            if (!Set(ref _selectedPlayer, value)) return;
            if (value != null) NoteTarget(TargetKind.Player);
            CommandManager.InvalidateRequerySuggested();
            Raise(nameof(MapTarget));
            Raise(nameof(TeleportHereHeader));
            SelectedPlayerChanged?.Invoke();
            RecomputeHeatmap();   // a per-player heatmap follows the selection (no-op while the heatmap is off)
            RecomputeAssociations(); // the link list refocuses on the selection too (no-op while off)
            // Selecting a player only highlights them; it never recentres the map. Centring is an explicit
            // action: the player list's right-click "Show last location" (ShowLastLocationCommand).
        }
    }

    /// <summary>Raised whenever the selected player changes, so the map can refresh its highlight ring.</summary>
    public event Action? SelectedPlayerChanged;
    /// <summary>Raised when an explicit "Show last location" asks the map to recenter on a player.</summary>
    public event Action<PlayerRecord>? CenterOnPlayerRequested;

    private ICommand? _showLastLocation;
    /// <summary>Right-click "Show last location": recenter the map on the selected player's last-known position.</summary>
    public ICommand ShowLastLocationCommand => _showLastLocation ??= new RelayCommand(() =>
    {
        if (SelectedPlayer is { Location: { } } p) CenterOnPlayerRequested?.Invoke(p);
        else Status = "That player has no known location yet (refresh players first).";
    }, () => SelectedPlayer?.Location != null);

    /// <summary>Select a player picked on the map: highlight them everywhere (centring is never automatic).</summary>
    public void SelectPlayerFromMap(PlayerRecord p) => SelectedPlayer = p;

    // Destination for a player-to-player teleport. SCUM has no "#TeleportTo A B" command (it answers "unknown
    // command"), so moving one player onto another is done with the verified #Teleport {x} {y} {z} {player}
    // against this player's last-known position.
    private PlayerRecord? _teleportDest;
    public PlayerRecord? TeleportDest
    {
        get => _teleportDest;
        set { if (Set(ref _teleportDest, value)) { Raise(nameof(TeleportDestLabel)); CommandManager.InvalidateRequerySuggested(); } }
    }
    public string TeleportDestLabel => TeleportDest is { } d
        ? $"Destination: {(string.IsNullOrWhiteSpace(d.Nickname) ? d.SteamId : d.Nickname)}"
        : "No destination set — pick a player and press Mark dest";

    private string _playerAmount = "";
    public string PlayerAmount { get => _playerAmount; set => Set(ref _playerAmount, value); }

    private string _playerCurrency = "Normal";
    public string PlayerCurrency { get => _playerCurrency; set => Set(ref _playerCurrency, value); }
    public string[] Currencies { get; } = { "Normal", "Gold" };

    private string _knockoutSeconds = "30";
    public string KnockoutSeconds { get => _knockoutSeconds; set => Set(ref _knockoutSeconds, value); }

    private Bookmark? _selectedBookmark;
    public Bookmark? SelectedBookmark { get => _selectedBookmark; set { if (Set(ref _selectedBookmark, value)) CommandManager.InvalidateRequerySuggested(); } }

    private string _bookmarkTarget = "";
    public string BookmarkTarget { get => _bookmarkTarget; set { if (Set(ref _bookmarkTarget, value)) Raise(nameof(CaptureLocationLabel)); } }
    public string CaptureLocationLabel => string.IsNullOrWhiteSpace(_bookmarkTarget) ? "Capture my location" : "Capture target's location";

    private MacroViewModel? _selectedMacro;
    public MacroViewModel? SelectedMacro { get => _selectedMacro; set { if (Set(ref _selectedMacro, value)) CommandManager.InvalidateRequerySuggested(); } }

    private string _macroTarget = "";
    public string MacroTarget { get => _macroTarget; set => Set(ref _macroTarget, value); }

    private string _itemCode = "";
    public string ItemCode { get => _itemCode; set { if (Set(ref _itemCode, value)) { RefreshItemMatches(); Raise(nameof(FavoriteItemLabel)); } } }

    private string _itemAmount = "1";
    public string ItemAmount { get => _itemAmount; set => Set(ref _itemAmount, value); }

    private string _itemStack = "";
    public string ItemStack { get => _itemStack; set => Set(ref _itemStack, value); }

    private bool _itemStackFull;
    public bool ItemStackFull { get => _itemStackFull; set => Set(ref _itemStackFull, value); }

    /// <summary>Full when ticked; else the typed StackCount; else Full for a magazine if "Fill magazines" is on.</summary>
    private string SpawnerStack(string code)
    {
        var full = Settings.FullStackCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (ItemStackFull) return full;
        if (!string.IsNullOrWhiteSpace(ItemStack)) return ItemStack;
        return Settings.SpawnerFillMagazines && ItemCatalog.MagazineMatcher(Settings.MagazinePattern)(code.Trim()) ? full : "";
    }

    private string _vehicleCode = "";
    public string VehicleCode { get => _vehicleCode; set { if (Set(ref _vehicleCode, value)) { RefreshVehicleMatches(); Raise(nameof(FavoriteVehicleLabel)); } } }

    private int _historyCursor = -1;

    // ---------------------------------------------------------------- commands

    public ICommand SendCommand { get; }
    public ICommand CopyCommand { get; }
    public ICommand SendFreeformCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand RefreshPlayersCommand { get; }
    public ICommand PastePlayersCommand { get; }
    public ICommand ClearPlayersCommand { get; }
    public ICommand PlayerActionCommand { get; }
    public ICommand UsePlayerAsTargetCommand { get; }
    public ICommand MarkTeleportDestCommand { get; }
    public ICommand MovePlayerToDestCommand { get; }
    public ICommand AddBookmarkCommand { get; }
    public ICommand TeleportBookmarkCommand { get; }
    public ICommand CaptureLocationCommand { get; }
    public ICommand NewMacroCommand { get; }
    public ICommand DeleteMacroCommand { get; }
    public ICommand CheckMacroCommand { get; }
    public ICommand RunMacroCommand { get; }
    public ICommand SpawnItemCommand { get; }
    public ICommand SpawnVehicleCommand { get; }
    public ICommand ListItemsCommand { get; }
    public ICommand AddFavoriteItemCommand { get; }
    public ICommand RemoveFavoriteItemCommand { get; }
    public ICommand AddFavoriteVehicleCommand { get; }
    public ICommand RemoveFavoriteVehicleCommand { get; }
    public ICommand ResendCommand { get; }
    public ICommand ToFreeformCommand { get; }
    public ICommand ClearHistoryCommand { get; }
    public ICommand SaveSettingsCommand { get; }
    public ICommand ReloadCatalogCommand { get; }
    public ICommand EditCatalogCommand { get; }
    public ICommand OpenDataFolderCommand { get; }
    public ICommand RelaunchAsAdminCommand { get; }

    // ---------------------------------------------------------------- catalog / console

    private void LoadCatalog()
    {
        string? syncNote = null;
        try
        {
            // Keep an unedited user copy from silently shadowing a newer bundled catalog (refreshes it in place).
            var sync = CatalogSync.Reconcile(AppPaths.UserCatalog, AppPaths.BundledCatalog);
            syncNote = sync.Message;
            if (sync.Message != null) FileLog.Write("INFO", $"Catalog sync: {sync.Action} {sync.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            FileLog.Write("WARN", $"Catalog sync skipped: {ex.Message}");
        }

        try
        {
            _catalog = JsonStore.LoadCatalog(AppPaths.ActiveCatalog);
            LoadCustomCommands();
            Status = syncNote ?? $"Loaded {_catalog.Commands.Count} commands from {AppPaths.ActiveCatalog}.";
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidDataException)
        {
            Status = $"Catalog failed to load: {ex.Message}";
            FileLog.Write("ERROR", ex.ToString());
        }

        CommandsView = new ListCollectionView(_catalog.Commands) { Filter = MatchesSearch };
        CommandsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(CommandDef.Category)));
        Raise(nameof(CommandsView));
        SelectedCommand = null;
    }

    private bool MatchesSearch(object o)
    {
        if (string.IsNullOrWhiteSpace(_search)) return true;
        var c = (CommandDef)o;
        return c.Name.Contains(_search, StringComparison.OrdinalIgnoreCase)
            || c.Template.Contains(_search, StringComparison.OrdinalIgnoreCase)
            || c.Description.Contains(_search, StringComparison.OrdinalIgnoreCase);
    }

    private string DefaultFor(ParamDef p) =>
        p.Kind == ParamKind.Player && SelectedPlayer != null ? SelectedPlayer.SteamId : p.Default ?? "";

    private TemplateRenderer.Result? BuildPreview()
    {
        if (SelectedCommand == null) return null;
        // Typed placeholders use what you typed; the rest are filled from your position or the current target right now.
        var values = Fields.ToDictionary(f => f.Def.Name, f => (string?)f.Value);
        var problems = new List<string>();
        foreach (var f in Fields.Where(f => f.Def.Source != ParamSource.Typed))
        {
            values[f.Def.Name] = ResolveSourceValue(f.Def, out var problem);
            if (problem != null) problems.Add(problem);
        }
        var r = TemplateRenderer.Render(SelectedCommand, values);
        return problems.Count == 0 ? r : new TemplateRenderer.Result(r.Text, r.Errors.Concat(problems).ToList());
    }

    private void UpdatePreview()
    {
        var r = BuildPreview();
        Preview = r?.Text ?? "";
        PreviewProblem = r == null ? "" : string.Join("  ", r.Errors);
    }

    private async Task SendSelectedAsync()
    {
        var r = BuildPreview();
        if (r == null) return;
        if (!r.Ok) { Status = string.Join("  ", r.Errors); return; }
        await RunDefAsync(SelectedCommand!, r.Text);
    }

    private async Task SendFreeformAsync()
    {
        var check = CommandLine.Check(FreeformText);
        if (!check.Ok) { Status = check.Error!; return; }
        if (check.Warning != null) Status = check.Warning;
        if (await ExecuteAsync(new[] { check.Text })) FreeformText = "";
        _historyCursor = -1;
    }

    /// <summary>Up/Down in the freeform box walks back through sent lines like a shell.</summary>
    public void RecallHistory(int direction)
    {
        if (History.Count == 0) return;
        _historyCursor = Math.Clamp(_historyCursor + direction, -1, History.Count - 1);
        FreeformText = _historyCursor < 0 ? "" : History[_historyCursor].Text;
    }

    public async Task RunCatalogAsync(string id, Dictionary<string, string?> values)
    {
        var def = _catalog.Find(id);
        if (def == null) { Status = $"The command catalog has no '{id}' entry."; return; }
        var r = TemplateRenderer.Render(def, values);
        if (!r.Ok) { Status = $"{def.Name}: {string.Join("  ", r.Errors)}"; return; }
        await RunDefAsync(def, r.Text);
    }

    private async Task RunDefAsync(CommandDef def, string text)
    {
        if (def.Dangerous && Settings.ConfirmDangerous && !_confirm($"Send this command?\n\n{text}\n\n{def.Description}"))
            return;
        if (def.CapturesClipboard)
        {
            var output = await CaptureAsync(text);
            if (output != null) Status = $"Clipboard received ({output.Length} chars).";
            return;
        }
        await ExecuteAsync(new[] { text });
    }

    // ---------------------------------------------------------------- delivery

    private async Task<bool> ExecuteAsync(IReadOnlyList<string> lines)
    {
        // Every send path (Console, Spawner, raw box, macros, kits) passes here, so large spawns split once.
        lines = lines.SelectMany(l => CommandLine.SplitSpawn(l, Settings.MaxSpawnPerCommand)).ToList();
        if (lines.Count == 0) return false;
        if (Settings.DryRun)
        {
            foreach (var l in lines) Record(l, "dry run");
            Status = $"Dry run: {lines.Count} line(s) logged, nothing sent. Turn off Dry run to send.";
            return true;
        }
        return await GuardedAsync(async ct =>
        {
            await _game.SendAsync(Settings, lines, _ownWindow(), ct);
            foreach (var l in lines) Record(l, "sent");
            Status = $"Sent {lines.Count} line(s).";
        }) ;
    }

    private async Task<string?> CaptureAsync(string line)
    {
        if (Settings.DryRun)
        {
            Record(line, "dry run");
            Status = "Dry run: this command reads the game's clipboard output, so it needs a live send.";
            return null;
        }
        string? output = null;
        await GuardedAsync(async ct =>
        {
            output = await _game.SendAndCaptureAsync(Settings, line, _ownWindow(), ct);
            Record(line, output == null ? "sent, no clipboard reply" : "sent, clipboard read");
            if (output == null)
                Status = "The game did not put anything on the clipboard. Copy the chat output yourself and use Paste list.";
        });
        return output;
    }

    private async Task<bool> GuardedAsync(Func<CancellationToken, Task> work)
    {
        IsBusy = true;
        _cts = new CancellationTokenSource();
        try
        {
            await work(_cts.Token);
            return true;
        }
        catch (OperationCanceledException ex)
        {
            Status = string.IsNullOrEmpty(ex.Message) || ex.Message.StartsWith("The operation") ? "Stopped." : ex.Message;
            return false;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Status = ex.Message;
            FileLog.Write("WARN", ex.Message);
            return false;
        }
        finally
        {
            IsBusy = false;
            _cts.Dispose();
            _cts = null;
        }
    }

    private void Record(string text, string status)
    {
        History.Insert(0, new HistoryEntry { Time = DateTime.Now, Text = text, Status = status });
        while (History.Count > Math.Max(10, Settings.HistoryLimit)) History.RemoveAt(History.Count - 1);
        FileLog.Write("CMD", $"{status}: {text}");
        Save();
    }

    private void ProbeGame()
    {
        var s = _game.Probe(Settings.ProcessName);
        if (!s.Found) { GameOk = false; GameStatusText = $"{Settings.ProcessName} not running"; return; }
        if (GameLink.InputBlockedByElevation(s)) { GameOk = false; GameStatusText = "Game is elevated: restart SACC as admin"; return; }
        GameOk = true;
        GameStatusText = $"{Settings.ProcessName} found (pid {s.ProcessId})";
    }

    // ---------------------------------------------------------------- players

    private async Task RefreshPlayersAsync()
    {
        var def = _catalog.Find("list-players-copy");
        if (def == null) { Status = "The command catalog has no 'list-players-copy' entry."; return; }
        var output = await CaptureAsync(def.Template);
        if (output != null) MergePlayers(output);
    }

    private void PastePlayers()
    {
        var text = GameLink.TryGetClipboardText();
        if (string.IsNullOrWhiteSpace(text)) { Status = "Clipboard is empty. Copy the #ListPlayers output first."; return; }
        MergePlayers(text);
    }

    private void MergePlayers(string text)
    {
        var parsed = Parsing.ParsePlayerList(text);
        if (parsed.Count == 0) { Status = "No SteamID64s found in that text."; return; }
        SahImport.MergePlayers(Players, parsed);
        RecordTracks(parsed);
        RecordPlayers(parsed);
        // #ListPlayers lists who is online, so this batch is the new "online now" set.
        _profile.PlayersListedAt = parsed.Max(p => p.LastSeen);
        RefreshPlayersView();
        Status = $"Imported {parsed.Count} player(s).";
        Save();
    }

    public ListCollectionView PlayersView { get; }

    private string _playerSearch = "";
    public string PlayerSearch { get => _playerSearch; set { if (Set(ref _playerSearch, value ?? "")) RefreshPlayersView(); } }

    // The list shows who is online now (the last #ListPlayers); a search reaches everyone, online or not,
    // so offline players stay findable without a separate filter toggle (the Database window has the full table).
    private bool PlayerVisible(PlayerRecord p)
    {
        if (_playerSearch.Length == 0)
            return _profile.PlayersListedAt is { } at && p.LastSeen >= at;
        return p.Nickname.Contains(_playerSearch, StringComparison.OrdinalIgnoreCase)
            || p.PlatformName.Contains(_playerSearch, StringComparison.OrdinalIgnoreCase)
            || p.SteamId.Contains(_playerSearch, StringComparison.OrdinalIgnoreCase);
    }

    private void RefreshPlayersView()
    {
        PlayersView.Refresh();
        Raise(nameof(MapOnlineLabel));
        Raise(nameof(MapOnlineTip));
        RecomputeAreaTargeting();   // area occupancy + spotlight follow the players
        EvaluateWatchboxes();       // enter/leave alerts fire off the same refresh
        EvaluatePatternBreaks();    // pattern-of-life: flag a player on at an odd hour / far from home
        EvaluateEffects();          // BDA: a fresh read can now confirm a teleport landed
        MapChanged?.Invoke();
    }

    private Task PlayerActionAsync(object? parameter)
    {
        if (SelectedPlayer == null || parameter is not string id) return Task.CompletedTask;
        return RunCatalogAsync(id, new()
        {
            ["player"] = SelectedPlayer.SteamId,
            ["amount"] = PlayerAmount,
            ["currency"] = PlayerCurrency,
            ["seconds"] = KnockoutSeconds,
        });
    }

    // Move the selected player (teleportee) onto the marked destination player with #TeleportTo.
    private Task MovePlayerToDestAsync()
    {
        if (SelectedPlayer is not { } mover) { Status = "Select the player to move first."; return Task.CompletedTask; }
        if (TeleportDest is not { } dest) { Status = "Mark a destination player first (select one and press Mark dest)."; return Task.CompletedTask; }
        var destName = string.IsNullOrWhiteSpace(dest.Nickname) ? dest.SteamId : dest.Nickname;
        if (mover.SteamId == dest.SteamId) { Status = $"{destName} is both the player to move and the destination."; return Task.CompletedTask; }
        return RunCatalogAsync("teleport-to-other", new()
        {
            ["destination"] = dest.SteamId,
            ["teleportee"] = mover.SteamId,
        });
    }

    // ---------------------------------------------------------------- locations

    private Task TeleportBookmarkAsync()
    {
        var b = SelectedBookmark!;
        // No target means "me": #Teleport without a player argument moves the admin.
        var target = BookmarkTarget.Trim();
        return RunCatalogAsync("teleport", new()
        {
            ["player"] = target,
            ["x"] = b.X.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["y"] = b.Y.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["z"] = b.Z.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });
    }

    private async Task CaptureLocationAsync()
    {
        // No target = you: a bare "#Location" answers with your own position.
        var target = BookmarkTarget.Trim();

        Vec3 v;
        if (Settings.DryRun)
        {
            // Without a live game, accept coordinates the user copied by hand.
            if (!Parsing.TryParseLocation(GameLink.TryGetClipboardText(), out v))
            { Status = "Dry run: couldn't find X/Y/Z coordinates in the clipboard."; return; }
        }
        else if (File.Exists(AppPaths.ScumClientLog))
        {
            // The reply only goes to chat, but SCUM.log echoes it, so read it from there.
            var def = _catalog.Find("location");
            if (def == null) { Status = "The command catalog has no 'location' entry."; return; }
            var r = TemplateRenderer.Render(def, new Dictionary<string, string?> { ["player"] = target });
            if (!r.Ok) { Status = string.Join("  ", r.Errors); return; }
            if (await LocationFromLogAsync(r.Text) is not { } found)
            {
                Status = $"{r.Text} sent, but no location reply reached SCUM's log within 5 s."
                         + (target.Length > 0 ? " Check the player's name or SteamID64." : "");
                return;
            }
            v = found;
        }
        else
        {
            // No log to read: fall back to the clipboard form, which needs a player ("#Location true" looks for a player named 'true').
            var who = target.Length > 0 ? target : Settings.MySteamId.Trim();
            if (who.Length == 0) { Status = $"Can't read SCUM's log ({AppPaths.ScumClientLog}); set your SteamID64 in Settings to use the clipboard instead."; return; }
            var def = _catalog.Find("location-copy");
            if (def == null) { Status = "The command catalog has no 'location-copy' entry."; return; }
            var r = TemplateRenderer.Render(def, new Dictionary<string, string?> { ["player"] = who });
            if (!r.Ok) { Status = string.Join("  ", r.Errors); return; }
            if (!Parsing.TryParseLocation(await CaptureAsync(r.Text), out v))
            { Status = "Couldn't find X/Y/Z coordinates in the clipboard."; return; }
        }

        var name = target.Length == 0 || target == Settings.MySteamId.Trim() ? "Me" : target;
        var b = new Bookmark { Name = $"{name} {DateTime.Now:HH:mm:ss}", X = v.X, Y = v.Y, Z = v.Z };
        Bookmarks.Add(b);
        SelectedBookmark = b;
        Status = $"Saved location {v}.";
        Save();
    }

    /// <summary>Sends <paramref name="line"/> and waits up to 5 s for its X/Y/Z reply to show up in SCUM.log.</summary>
    private async Task<Vec3?> LocationFromLogAsync(string line)
    {
        var log = AppPaths.ScumClientLog;
        long seen = new FileInfo(log).Length;
        Vec3? found = null;
        await GuardedAsync(async ct =>
        {
            await _game.SendAsync(Settings, new[] { line }, _ownWindow(), ct);
            Record(line, "sent");
            for (var waited = 0; waited < 5000 && found == null; waited += 150)
            {
                await Task.Delay(150, ct);
                var length = new FileInfo(log).Length;
                if (length < seen) seen = 0; // the game restarted with a new log
                if (length > seen && Parsing.TryParseLogLocation(await ReadSharedAsync(log, seen), out var v)) found = v;
            }
        });
        return found;
    }

    // ---------------------------------------------------------------- macros

    private MacroScript.Result ParseMacro()
    {
        var vars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["player"] = MacroTarget,
            ["me"] = Settings.MySteamId,
        };
        return MacroScript.Parse(SelectedMacro?.Script ?? "", vars);
    }

    private void ReportMacro(MacroScript.Result r)
    {
        Status = r.Ok
            ? $"Macro OK: {r.Steps.OfType<MacroScript.SendStep>().Count()} command(s)."
            : string.Join("  ", r.Errors);
    }

    private async Task RunMacroAsync()
    {
        var r = ParseMacro();
        if (!r.Ok) { ReportMacro(r); return; }
        Save();
        var commands = r.Steps.OfType<MacroScript.SendStep>().Select(s => s.Text).ToList();
        if (!_confirm($"Run macro '{SelectedMacro!.Name}' ({commands.Count} command(s))?\n\n{string.Join("\n", commands)}"))
            return;

        int sent = 0;
        foreach (var step in r.Steps)
        {
            if (step is MacroScript.WaitStep w)
            {
                if (!Settings.DryRun) await Task.Delay(w.Milliseconds);
                continue;
            }
            if (!await ExecuteAsync(new[] { ((MacroScript.SendStep)step).Text }))
            {
                Status = $"Macro stopped at line {step.Line}. {Status}";
                return;
            }
            sent++;
        }
        Status = $"Macro '{SelectedMacro.Name}' finished: {sent} command(s){(Settings.DryRun ? " (dry run)" : "")}.";
    }

    // ---------------------------------------------------------------- misc

    private void AddFavorite(ObservableCollection<string> list, string code)
    {
        code = code.Trim();
        if (code.Length == 0 || code.Contains(' ') || list.Contains(code, StringComparer.OrdinalIgnoreCase)) return;
        list.Add(code);
        RebuildItemCatalog();
        Save();
    }

    /// <summary>Adds the code to the favorites list, or removes it if it is already there.</summary>
    private void ToggleFavorite(ObservableCollection<string> list, string? code)
    {
        code = code?.Trim();
        if (string.IsNullOrEmpty(code) || code.Contains(' ')) return;
        var existing = list.FirstOrDefault(f => f.Equals(code, StringComparison.OrdinalIgnoreCase));
        if (existing != null) list.Remove(existing);
        else list.Add(code);
        RebuildItemCatalog();
        Save();
    }

    private void EditCatalog()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Root);
            if (!File.Exists(AppPaths.UserCatalog))
            {
                File.Copy(AppPaths.BundledCatalog, AppPaths.UserCatalog);
                // Record what this copy was made from, so later edits are recognised and the copy isn't auto-refreshed over.
                CatalogSync.RecordSource(AppPaths.UserCatalog, AppPaths.BundledCatalog);
            }
            Process.Start(new ProcessStartInfo(AppPaths.UserCatalog) { UseShellExecute = true });
            Status = "Editing your catalog copy. Save it, then press Reload catalog.";
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            Status = $"Couldn't open the catalog: {ex.Message}";
        }
    }

    private void RelaunchAsAdmin()
    {
        try
        {
            Save();
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
            Application.Current.Shutdown();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Status = "Restart as administrator was canceled.";
        }
    }

    private static Profile LoadProfile()
    {
        try
        {
            var (profile, clean) = JsonStore.LoadProfileResilient(AppPaths.Profile);
            if (!clean)
            {
                // The file didn't fully parse (e.g. a schema change after an upgrade), but the player's settings were
                // salvaged. Keep a copy of the old file rather than discarding it; the next save rewrites it cleanly.
                var aside = AppPaths.Profile + $".broken-{DateTime.Now:yyyyMMddHHmmss}";
                try { File.Copy(AppPaths.Profile, aside, overwrite: true); } catch (IOException) { }
                FileLog.Write("WARN", $"Profile didn't fully parse; kept your settings and copied the old file to {aside}");
            }

            profile.Migrate();
            return profile;
        }
        catch (IOException ex)
        {
            FileLog.Write("ERROR", $"Profile unreadable: {ex.Message}");
            return new Profile();
        }
    }

    public void Save()
    {
        _profile.Players = Players.ToList();
        _profile.Flags = Flags.ToList();
        _profile.Bookmarks = Bookmarks.ToList();
        _profile.Macros = Macros.Select(m => m.ToModel()).ToList();
        _profile.Kits = Kits.ToList();
        _profile.FavoriteItems = FavoriteItems.ToList();
        _profile.FavoriteVehicles = FavoriteVehicles.ToList();
        _profile.Containers = ContainerPresets.ToList();
        _profile.History = History.ToList();
        try { JsonStore.Save(AppPaths.Profile, _profile); }
        catch (IOException ex) { Status = $"Couldn't save profile: {ex.Message}"; }
    }
}
