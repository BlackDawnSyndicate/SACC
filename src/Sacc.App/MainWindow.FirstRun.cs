using System.Windows;
using Sacc.App.Infrastructure;
using Sacc.Core;

namespace Sacc.App;

/// <summary>
/// The first-time setup questions, asked once when the window opens: whether to turn location sharing on, and, if so,
/// whether to use the built-in server or set up your own. Nothing is broadcast until these are answered.
/// </summary>
public partial class MainWindow
{
    private const string ShareOnChoice = "Turn sharing on";
    private const string ShareOffChoice = "Keep it off";
    private const string AdminChoice = "Yes, I'm a server admin";
    private const string PlayerChoice = "No, PNUT only";

    private void RunFirstTimeSetup()
    {
        if (!_vm.NeedsShareSetup) return;

        var role = ChoiceDialog.Ask(this,
            "Welcome to SACC.\n\n" +
            "Are you a server admin? Admins get the full SACC with the admin tools. " +
            "Everyone else starts on PNUT only, the navigation and location-sharing view.\n\n" +
            "The PNUT checkbox in the header switches between them at any time.",
            AdminChoice, PlayerChoice);
        if (role is null) return;   // closed without choosing: ask again next time
        _vm.SetServerAdmin(role == AdminChoice);

        var answer = ChoiceDialog.Ask(this,
            "Welcome to SACC.\n\n" +
            "Location sharing shows your group on the map, and lets them see where you are. " +
            "Would you like to turn it on?\n\nYou can change this later in Settings → Location sharing.",
            ShareOnChoice, ShareOffChoice);
        if (answer is null) return;   // closed without choosing: ask again next time

        var sharingOn = answer == ShareOnChoice;
        _vm.FinishShareSetup(sharingOn);
        if (!sharingOn) return;

        var server = ChoiceDialog.Ask(this,
            "Which server should SACC use?\n\n" +
            $"{PnutServerList.BuiltInName} is the group's server. Or set up your own server now, " +
            "with a channel id, a webhook and an optional bot token.",
            $"Use {PnutServerList.BuiltInName}", "Set up my own server");
        if (server is null || server.StartsWith("Use ", StringComparison.Ordinal))
        {
            _vm.SelectPnutServer(null);   // the built-in server
            if (!DiscordDefaults.HasAny)
            {
                MessageBox.Show(this,
                    "This build has no built-in server, so sharing needs your own server. Set it up in Settings → Location sharing.",
                    "No built-in server", MessageBoxButton.OK, MessageBoxImage.Information);
                OpenSettings();
            }
            return;
        }

        OpenSettings();   // set up your own server
    }
}
