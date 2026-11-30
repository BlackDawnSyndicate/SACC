using System.Windows;
using System.Windows.Controls;

namespace Sacc.App;

/// <summary>A small modal prompt with a message and up to a handful of labelled buttons; returns the clicked label.</summary>
public partial class ChoiceDialog : Window
{
    private string? _choice;

    private ChoiceDialog(string message, string? checkboxLabel, bool checkboxChecked, IReadOnlyList<string> choices)
    {
        InitializeComponent();
        MessageText.Text = message;
        if (checkboxLabel is not null)
        {
            OptionCheck.Content = checkboxLabel;
            OptionCheck.IsChecked = checkboxChecked;
            OptionCheck.Visibility = Visibility.Visible;
        }

        for (var i = 0; i < choices.Count; i++)
        {
            var label = choices[i];
            var button = new Button
            {
                Content = label,
                MinWidth = 96,
                Margin = new Thickness(i == 0 ? 0 : 8, 0, 0, 0),
                IsDefault = i == 0,
                IsCancel = i == choices.Count - 1,
            };
            button.Click += (_, _) => { _choice = label; DialogResult = true; };
            Buttons.Children.Add(button);
        }
    }

    /// <summary>Shows the prompt over <paramref name="owner"/>; returns the clicked label, or null if dismissed.</summary>
    public static string? Ask(Window owner, string message, params string[] choices) =>
        Ask(owner, message, null, false, choices).Choice;

    /// <summary>
    /// Shows the prompt with an extra checkbox (e.g. a copy/move toggle); returns the clicked label (null if dismissed)
    /// and whether the checkbox was ticked.
    /// </summary>
    public static (string? Choice, bool Checked) Ask(Window owner, string message, string? checkboxLabel, bool checkboxChecked, params string[] choices)
    {
        var dialog = new ChoiceDialog(message, checkboxLabel, checkboxChecked, choices) { Owner = owner };
        var ok = dialog.ShowDialog() == true;
        return (ok ? dialog._choice : null, ok && dialog.OptionCheck.IsChecked == true);
    }
}
