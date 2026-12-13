using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using Sacc.Core;
using Sacc.Core.Model;

namespace Sacc.App;

/// <summary>Editor for one custom console command. Each {placeholder} in the chat line becomes a parameter row,
/// whose kind, default and hint you set here.</summary>
public partial class CustomCommandWindow : Window
{
    private readonly CommandDef? _existing;
    private readonly IReadOnlyList<string> _takenIds;
    private readonly ObservableCollection<ParamDef> _params = new();

    /// <summary>The finished command, when the user pressed Save.</summary>
    public CommandDef? Result { get; private set; }

    /// <summary>True when the user pressed Delete on an existing command.</summary>
    public bool DeleteRequested { get; private set; }

    public CustomCommandWindow(CommandDef? existing, IEnumerable<string> takenIds)
    {
        InitializeComponent();
        _existing = existing;
        _takenIds = takenIds.ToList();
        ParamGrid.ItemsSource = _params;
        // Choice needs a list of options the editor doesn't offer yet, so it's left out.
        KindColumn.ItemsSource = Enum.GetValues<ParamKind>().Where(k => k != ParamKind.Choice).ToList();
        SourceColumn.ItemsSource = Enum.GetValues<ParamSource>().ToList();

        if (existing == null)
        {
            Title = "New custom command";
            return;
        }
        Title = "Edit custom command";
        DeleteButton.Visibility = Visibility.Visible;
        NameBox.Text = existing.Name;
        DescriptionBox.Text = existing.Description;
        DangerousBox.IsChecked = existing.Dangerous;
        foreach (var p in existing.Params) _params.Add(p);
        TemplateBox.Text = existing.Template;   // the handler below keeps the parameter rows in step with it
    }

    // One parameter row per placeholder, keeping the settings of rows that already exist.
    private void TemplateBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var wanted = CustomCommands.ParamsFor(TemplateBox.Text, _params);
        if (wanted.Select(p => p.Name).SequenceEqual(_params.Select(p => p.Name), StringComparer.OrdinalIgnoreCase)) return;
        _params.Clear();
        foreach (var p in wanted) _params.Add(p);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var errors = CustomCommands.Validate(NameBox.Text, TemplateBox.Text, _params);
        if (errors.Count > 0) { ErrorText.Text = string.Join("  ", errors); return; }
        var id = _existing?.Id ?? CustomCommands.NewId(NameBox.Text, _takenIds);
        Result = CustomCommands.Build(id, NameBox.Text, TemplateBox.Text, DescriptionBox.Text,
                                      DangerousBox.IsChecked == true, _params);
        DialogResult = true;
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, $"Delete '{_existing?.Name}'? This can't be undone.", "SACC",
                            MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        DeleteRequested = true;
        DialogResult = true;
    }
}
