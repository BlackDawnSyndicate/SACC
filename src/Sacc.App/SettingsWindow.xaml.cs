using System.Windows;
using Sacc.App.ViewModels;

namespace Sacc.App;

/// <summary>Settings: one window with a tab per category (Location sharing, Admin self). The header's Settings menu opens
/// it on the category picked; you can still move between tabs. Shares the main window's view-model.</summary>
public partial class SettingsWindow : Window
{
    private readonly MainViewModel _vm;

    public SettingsWindow(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
    }

    /// <summary>Select the tab for a menu category: "Sharing" or "Cheats".</summary>
    public void ShowCategory(string category) =>
        SettingsTabs.SelectedItem = category == "Cheats" ? CheatsTab : SharingTab;

    // The cheat hotkeys' Clear buttons (the TacHUD ones stay in the main window).
    private void ClearGodModeHotkey_Click(object sender, RoutedEventArgs e) => _vm.HotkeyGodMode = "";
    private void ClearImmortalityHotkey_Click(object sender, RoutedEventArgs e) => _vm.HotkeyImmortality = "";
    private void ClearInfiniteAmmoHotkey_Click(object sender, RoutedEventArgs e) => _vm.HotkeyInfiniteAmmo = "";
}
