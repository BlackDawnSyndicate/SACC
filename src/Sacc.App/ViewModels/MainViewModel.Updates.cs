namespace Sacc.App.ViewModels;

/// <summary>
/// The update-check setting. The check itself (GitHub request, prompts, download) lives in the window, because it
/// shows dialogs; this part only holds what the Settings window binds to.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>Settings: check GitHub for a newer SACC each time SACC starts. The Help menu's Check for updates works either way.</summary>
    public bool CheckForUpdates
    {
        get => Settings.CheckForUpdates;
        set
        {
            if (value == Settings.CheckForUpdates) return;
            Settings.CheckForUpdates = value;
            Raise();
            Save();
        }
    }
}
