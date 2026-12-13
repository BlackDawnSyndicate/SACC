using System.Windows;
using System.Windows.Input;
using Sacc.App.ViewModels;

namespace Sacc.App;

/// <summary>Developer Options: the Options tab (Dry run, input mode) and the Console, where you can also define your
/// own commands. Shares the main window's view-model, so the console sends through the same path as everything else.</summary>
public partial class DeveloperWindow : Window
{
    private readonly MainViewModel _vm;

    public DeveloperWindow(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
    }

    public void ShowConsole() => DevTabs.SelectedItem = ConsoleTab;

    private void NewCustomCommand_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new CustomCommandWindow(null, _vm.CommandIds) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.Result is { } def) _vm.SaveCustomCommand(def);
    }

    private void EditCustomCommand_Click(object sender, RoutedEventArgs e)
    {
        var sel = _vm.SelectedCommand;
        if (sel == null) { _vm.Status = "Pick a command on the left first."; return; }
        if (!_vm.IsCustomCommand(sel))
        {
            _vm.Status = "Only your own commands can be edited here. Use New custom command to make one.";
            return;
        }
        var dlg = new CustomCommandWindow(sel, _vm.CommandIds) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        if (dlg.DeleteRequested) _vm.DeleteCustomCommand(sel.Id);
        else if (dlg.Result is { } def) _vm.SaveCustomCommand(def);
    }

    private void DeleteCustomCommand_Click(object sender, RoutedEventArgs e)
    {
        var sel = _vm.SelectedCommand;
        if (sel == null || !_vm.IsCustomCommand(sel)) { _vm.Status = "Pick one of your own commands to delete."; return; }
        if (MessageBox.Show(this, $"Delete '{sel.Name}'? This can't be undone.", "SACC",
                            MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _vm.DeleteCustomCommand(sel.Id);
    }

    // Up/Down in the freeform box walks back through sent lines like a shell; Enter sends.
    private void FreeformBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                if (_vm.SendFreeformCommand.CanExecute(null)) _vm.SendFreeformCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Up:
                _vm.RecallHistory(+1);
                FreeformBox.CaretIndex = FreeformBox.Text.Length;
                e.Handled = true;
                break;
            case Key.Down:
                _vm.RecallHistory(-1);
                FreeformBox.CaretIndex = FreeformBox.Text.Length;
                e.Handled = true;
                break;
        }
    }
}
