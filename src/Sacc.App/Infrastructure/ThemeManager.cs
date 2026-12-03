using System.Windows;
using System.Windows.Media;

namespace Sacc.App.Infrastructure;

/// <summary>
/// Colour schemes for SACC. Each scheme sets the header bar, the accent (the "SACC" title, section headings and the
/// primary button), the body/panel colour, the default text colour, the input (field) colour and the muted-text colour.
/// Light schemes use dark text on a tinted panel; the dark schemes (Multicam, Night, Sunset, Raider, Punk) use light text
/// on a dark panel. The brushes live in App.xaml as shared, mutable resources, so changing a brush's
/// <see cref="SolidColorBrush.Color"/> re-themes every control that uses it live, without a restart. A few native-control
/// bits (combo-box drop-downs, button hover) keep the system chrome.
/// </summary>
public static class ThemeManager
{
    public sealed record Theme(string Name, string Header, string Accent, string Panel, string Muted, string Text, string Field, string Border);

    public const string Default = "Default";

    //                       Name        Header     Accent     Panel      Muted      Text       Field      Border
    public static readonly IReadOnlyList<Theme> Themes = new[]
    {
        new Theme(Default,   "#1F2A30", "#C8641E", "#F4F5F6", "#6B7780", "#23292E", "#FFFFFF", "#D7DCE0"),
        new Theme("Urban",   "#2B2F33", "#6FB0D6", "#5A6670", "#AEB8C0", "#EDF0F2", "#4C5862", "#6E7A84"),
        new Theme("Desert",  "#5E4E33", "#9A6E12", "#E8DCC2", "#786A4A", "#3A3020", "#F4ECD6", "#D2C4A4"),
        new Theme("Woodland","#2F3A26", "#8FC04E", "#3D4634", "#AEBC98", "#EEF2E6", "#42502F", "#637552"),
        new Theme("Multicam","#281F12", "#9CBB4E", "#342B1B", "#A2967A", "#ECE4D2", "#3F3522", "#4E4129"),
        new Theme("Arctic",  "#39515F", "#1683A8", "#D4E6EF", "#556673", "#1E2E38", "#ECF5FA", "#B6CEDA"),
        new Theme("Clown",   "#6A2EA0", "#D81E8E", "#F0DAEE", "#845A96", "#35153E", "#FBEDF9", "#DCBCD6"),
        new Theme("Night",   "#0C1018", "#5A90E0", "#141A28", "#8089A0", "#E6EAF2", "#1E2638", "#2A3242"),
        new Theme("Sunset",  "#132A4A", "#FF8A3D", "#16263F", "#7E93B4", "#EAF0F8", "#1E324F", "#2E486B"),
        new Theme("Raider",  "#141010", "#E24B3E", "#1E1414", "#9A7C7C", "#F0E2E2", "#2A1C1C", "#352626"),
        new Theme("Punk",    "#0F0A10", "#FF1E90", "#18131A", "#A484A4", "#F2E4EE", "#241D28", "#30262E"),
        // Accessibility: maximum contrast on black. The accent is a blue dark enough that the white text the
        // templates put on accent-filled selections stays legible (a yellow accent would fail that).
        new Theme("High Contrast","#000000", "#3A86FF", "#000000", "#CFCFCF", "#FFFFFF", "#121212", "#FFFFFF"),
    };

    public static IEnumerable<string> Names => Themes.Select(t => t.Name);

    /// <summary>Applies the named scheme to the live resource brushes (falls back to the default for an unknown name).</summary>
    public static void Apply(string? name)
    {
        var theme = Themes.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) ?? Themes[0];
        if (Application.Current?.Resources is not { } res)
        {
            return;
        }

        Set(res, "HeaderBrush", theme.Header);
        Set(res, "AccentBrush", theme.Accent);
        Set(res, "PanelBrush", theme.Panel);
        Set(res, "MutedBrush", theme.Muted);
        Set(res, "TextBrush", theme.Text);
        Set(res, "FieldBrush", theme.Field);
        Set(res, "BorderBrush", theme.Border);

        // A translucent tint of the accent, for highlighting kit rows that match the add-item text.
        var accent = (Color)ColorConverter.ConvertFromString(theme.Accent);
        res["MatchHighlightBrush"] = new SolidColorBrush(Color.FromArgb(0x3C, accent.R, accent.G, accent.B));

        // Elevation surfaces: a card sits between the body (Panel) and the input (Field); the overlay sits a
        // step further, for popups/flyouts. Derived from the scheme so every theme gets coherent elevation.
        var panel = (Color)ColorConverter.ConvertFromString(theme.Panel);
        var field = (Color)ColorConverter.ConvertFromString(theme.Field);
        res["CardBrush"] = new SolidColorBrush(Lerp(panel, field, 0.6));
        res["OverlayBrush"] = new SolidColorBrush(Lerp(panel, field, 0.85));

        // Danger/success now follow the scheme's lightness so they stay legible: deeper on light panels,
        // brighter on dark ones. Themed here and consumed via DynamicResource (S-006), no load-time islands.
        var dark = Luminance(panel) < 0.5;
        Set(res, "ErrorBrush", dark ? "#F2574C" : "#B3261E");
        Set(res, "OkBrush", dark ? "#5FCB6B" : "#2E7D32");
    }

    // Replace the resource (not mutate): resources can resolve frozen, and DynamicResource consumers update on replace.
    private static void Set(ResourceDictionary res, string key, string hex) =>
        res[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

    // Linear blend between two colours (t = 0 → a, t = 1 → b), for deriving elevation surfaces.
    private static Color Lerp(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t),
        (byte)(a.G + (b.G - a.G) * t),
        (byte)(a.B + (b.B - a.B) * t));

    // Perceptual-ish relative luminance (0 dark … 1 light), to pick scheme-appropriate danger/success.
    private static double Luminance(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
}
