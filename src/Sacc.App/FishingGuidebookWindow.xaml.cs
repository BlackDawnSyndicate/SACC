using System.Windows;
using Sacc.App.Map;
using Sacc.App.ViewModels;

namespace Sacc.App;

/// <summary>
/// The Fishing Guidebook popout: what's biting when (the time slider and species list) beside its own map. The map
/// is fed from the main map's layer stack by <see cref="MainWindow"/> and always shows the sea and freshwater under the
/// fish overlay, so the guidebook still reads correctly when those layers are hidden on the main map.
/// </summary>
public partial class FishingGuidebookWindow : Window
{
    public FishingGuidebookWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
    }

    /// <summary>The guidebook's own map, which the main window feeds with the same data as the main map.</summary>
    public MapView Map => GuideMap;
}
