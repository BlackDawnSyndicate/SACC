namespace Sacc.App.ViewModels;

/// <summary>
/// First-time setup for location sharing. Sharing is on by default, but the player is asked once, before anything is
/// broadcast, whether to keep it on. The window asks the questions and calls <see cref="FinishShareSetup"/> with the answer.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>True until the first-time sharing question has been answered.</summary>
    public bool NeedsShareSetup => !Settings.ShareSetupDone;

    /// <summary>Records the answer to the first-time question. <paramref name="sharingOn"/> turns location sharing and
    /// broadcasting on; false turns both off. Either way the question is not asked again.</summary>
    public void FinishShareSetup(bool sharingOn)
    {
        Settings.ShareSetupDone = true;
        Settings.ShareEnabled = sharingOn;
        Settings.ShareBroadcast = sharingOn;
        Save();
        Raise(nameof(ShareEnabled));
        Raise(nameof(ShareBroadcast));
        ApplySharing();
        Status = sharingOn
            ? "Location sharing is on. You can change this in Settings → Location sharing."
            : "Location sharing is off. You can turn it on in Settings → Location sharing.";
    }
}
