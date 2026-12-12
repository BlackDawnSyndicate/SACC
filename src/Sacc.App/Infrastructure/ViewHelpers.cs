using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Sacc.App.ViewModels;
using Sacc.Core.Model;

namespace Sacc.App.Infrastructure;

public sealed class ParamTemplateSelector : DataTemplateSelector
{
    public DataTemplate? Text { get; set; }
    public DataTemplate? Bool { get; set; }
    public DataTemplate? Choice { get; set; }
    public DataTemplate? Player { get; set; }

    public override DataTemplate? SelectTemplate(object item, DependencyObject container) =>
        (item as ParamFieldViewModel)?.Def.Kind switch
        {
            ParamKind.Bool => Bool,
            ParamKind.Choice => Choice,
            ParamKind.Player => Player,
            _ => Text,
        };
}

public sealed class ConfidenceBrushConverter : IValueConverter
{
    private static readonly Brush Verified = Frozen(0x00, 0x89, 0x7B);
    private static readonly Brush Documented = Frozen(0x2E, 0x7D, 0x32);
    private static readonly Brush Conflicting = Frozen(0xE0, 0x8A, 0x00);
    private static readonly Brush Unverified = Frozen(0x8E, 0x24, 0xAA);

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        Confidence.Verified => Verified,
        Confidence.Documented => Documented,
        Confidence.Conflicting => Conflicting,
        _ => Unverified,
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Keypad name ("B27") for a player's last position or a saved location.</summary>
public sealed class SectorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        PlayerRecord { Location: { } l } => Sacc.Core.SectorGrid.Island.KeypadName(l.X, l.Y),
        VehicleRecord v => Sacc.Core.SectorGrid.Island.KeypadName(v.Location.X, v.Location.Y),
        Bookmark b => Sacc.Core.SectorGrid.Island.KeypadName(b.X, b.Y),
        _ => "",
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}

/// <summary>Visible for an item code the game's #ListItems list doesn't contain.</summary>
public sealed class UnlistedCodeVisibilityConverter : IValueConverter
{
    /// <summary>Set by the view model whenever the item catalog is rebuilt.</summary>
    public static Func<string, bool> IsUnlisted { get; set; } = _ => false;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string code && IsUnlisted(code) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class NotEmptyToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string s && s.Length > 0 || value is not (string or null) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Visible when the bound bool is false (Collapsed when true) — the inverse of BooleanToVisibilityConverter.</summary>
public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Whether a kit folder group is expanded (not collapsed), for the kit list's group Expanders. The lookup is
/// wired to the view model so the collapsed state survives the list's refreshes.</summary>
public sealed class KitFolderExpandedConverter : IValueConverter
{
    /// <summary>Set by the view model: given a group name, is that folder expanded? Default: everything expanded.</summary>
    public static Func<object?, bool> IsExpanded { get; set; } = _ => true;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => IsExpanded(value);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>True when the first value (a code) contains the second (the add-item text), case-insensitively and
/// only while that text is non-empty. Drives the "this row matches what you're typing" highlight on kit rows.</summary>
public sealed class TextContainsConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values.Length == 2 && values[0] is string code
        && values[1] is string term && term.Trim() is { Length: > 0 } t
        && code.Contains(t, StringComparison.OrdinalIgnoreCase);

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
