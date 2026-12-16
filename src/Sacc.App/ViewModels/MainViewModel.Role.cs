namespace Sacc.App.ViewModels;

/// <summary>
/// The first-time role question: a server admin gets the full admin SACC, anyone else starts on PNUT only. The header's
/// PNUT checkbox switches between the two at any time.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>Records the answer to "are you a server admin?". An admin gets the full SACC; others get PNUT only.</summary>
    public void SetServerAdmin(bool isAdmin)
    {
        IsPlayerEdition = !isAdmin;   // persists, raises the edition labels, and rebuilds the layout
        Status = isAdmin
            ? "Full SACC is on. The PNUT checkbox in the header switches to PNUT only."
            : "PNUT only is on. Untick PNUT in the header for the full admin SACC.";
    }
}
