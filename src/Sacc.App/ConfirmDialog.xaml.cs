using System.Windows;

namespace Sacc.App;

/// <summary>A Yes/No confirmation that also offers a "Don't show this again" checkbox.</summary>
public partial class ConfirmDialog : Window
{
    private ConfirmDialog(string message)
    {
        InitializeComponent();
        MessageText.Text = message;
    }

    /// <summary>Shows the prompt modally over <paramref name="owner"/> and reports the choice
    /// and whether "Don't show this again" was ticked (only meaningful when confirmed).</summary>
    public static (bool Confirmed, bool DontAskAgain) Ask(Window owner, string message)
    {
        var dlg = new ConfirmDialog(message) { Owner = owner };
        var confirmed = dlg.ShowDialog() == true;
        return (confirmed, confirmed && dlg.DontAskAgainCheck.IsChecked == true);
    }

    private void Yes_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
