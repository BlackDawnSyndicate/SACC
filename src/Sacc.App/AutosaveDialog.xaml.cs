using System;
using System.Windows;
using System.Windows.Threading;

namespace Sacc.App;

/// <summary>
/// A sixty-second countdown before kit autosave runs. "Save now" or letting it run out saves; "Not yet" (or closing)
/// postpones. Shown by the view when the autosave timer is due and there are unsaved kit changes.
/// </summary>
public partial class AutosaveDialog : Window
{
    private readonly DispatcherTimer _timer;
    private int _remaining = 60;

    private AutosaveDialog()
    {
        InitializeComponent();
        UpdateText();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += Tick;
        _timer.Start();
    }

    private void Tick(object? sender, EventArgs e)
    {
        if (--_remaining > 0)
        {
            UpdateText();
            return;
        }

        _timer.Stop();
        DialogResult = true;   // ran out → go ahead and autosave
    }

    private void UpdateText() =>
        MessageText.Text = $"Saving all kit changes in {_remaining} second{(_remaining == 1 ? "" : "s")}.\n\n" +
                           "Choose Save now, or Not yet to stop this autosave (your edits stay unsaved until the next one or Save all kits).";

    /// <summary>Shows the countdown over <paramref name="owner"/>; true = save (Save now or timed out), false = postpone.</summary>
    public static bool Ask(Window owner) => new AutosaveDialog { Owner = owner }.ShowDialog() == true;

    private void SaveNow_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        base.OnClosed(e);
    }
}
