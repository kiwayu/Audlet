using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Audlet.Views;

public static class ThemeService
{
    public static bool IsDark { get; private set; } = true;

    public static void Start(Func<string?> nameGetter)
    {
        Apply(nameGetter());
        WhenSystemChanges(() => Application.Current.Dispatcher.BeginInvoke(() => Apply(nameGetter())));
    }

    // Windows' word that a preference changed can come before WPF has read the high contrast flag again, and with it the
    // old palette; WPF's own word that the flag changed comes once it has. Public so a test can count the repaints.
    public static void WhenSystemChanges(Action repaint)
    {
        SystemEvents.UserPreferenceChanged += (o, a) => repaint();
        SystemParameters.StaticPropertyChanged += (o, a) => { if (a.PropertyName == nameof(SystemParameters.HighContrast)) repaint(); };
    }

    public static void Apply(string? name)
    {
        var theme = ThemeCatalog.Resolve(name, SystemIsDark());
        IsDark = theme.IsDark;
        Application.Current.ThemeMode = theme.IsDark ? ThemeMode.Dark : ThemeMode.Light;
        Paint(Application.Current.Resources, theme, SystemParameters.HighContrast);
    }

    // Writes the brushes of a theme into r; hc is whether Windows has high contrast on.
    public static void Paint(ResourceDictionary r, Theme theme, bool hc)
    {
        // High contrast: the window, its text and the selection take the colours picked for Windows, whatever the theme.
        string window = SystemColors.WindowColor.ToString(), text = SystemColors.WindowTextColor.ToString();
        if (hc) theme = theme with { Bg1 = window, Bg2 = window, Bg3 = window, Text = text, Muted = text,
            Accent = SystemColors.HighlightColor.ToString(), AccentText = SystemColors.HighlightTextColor.ToString() };
        var white = theme.IsDark;
        r["BackgroundBrush"] = Frozen(new LinearGradientBrush(
            [new GradientStop(C(theme.Bg1), 0), new GradientStop(C(theme.Bg2), 0.55), new GradientStop(C(theme.Bg3), 1)],
            new Point(0, 0), new Point(1, 1)));
        Set(r, "GlassBrush", hc ? window : white ? "#1AFFFFFF" : "#66FFFFFF");
        // Tracks, empty covers and hover in high contrast: the window text, faint, so text, fills and thumbs show on them.
        Set(r, "GlassBorderBrush", hc ? "#66" + text[3..] : white ? "#26FFFFFF" : "#1F000000");
        Set(r, "GlassHoverBrush", hc ? "#33" + text[3..] : white ? "#33FFFFFF" : "#1F000000");
        Set(r, "GlassTextBrush", theme.Text);
        Set(r, "GlassMutedBrush", theme.Muted);
        Set(r, "AccentFillBrush", theme.Accent);
        Set(r, "AccentTextBrush", theme.AccentText);
        Set(r, "AccentSoftBrush", "#40" + theme.Accent[3..]);
        Set(r, "ScrimBrush", white ? "#66000000" : "#33000000");
        // Windows controls (tabs, check boxes, sliders, field underlines) take the theme accent instead of the Windows one.
        foreach (var k in (string[])["AccentFillColorDefaultBrush", "AccentFillColorSecondaryBrush", "AccentFillColorTertiaryBrush",
            "CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundFillCheckedPointerOver", "CheckBoxCheckBackgroundFillCheckedPressed",
            "CheckBoxCheckBackgroundStrokeChecked", "CheckBoxCheckBackgroundStrokeCheckedPointerOver", "CheckBoxCheckBackgroundStrokeCheckedPressed",
            "ToggleButtonBackgroundChecked", "ToggleButtonBackgroundCheckedPointerOver", "ToggleButtonBackgroundCheckedPressed",
            "SliderThumbBackground", "SliderThumbBackgroundPointerOver", "TextControlFocusedBorderBrush"])
            Set(r, k, theme.Accent);
        foreach (var k in (string[])["TextOnAccentFillColorPrimaryBrush", "CheckBoxCheckGlyphForeground", "CheckBoxCheckGlyphForegroundPressed",
            "ToggleButtonForegroundChecked", "ToggleButtonForegroundCheckedPressed"])
            Set(r, k, theme.AccentText);
        // Control rims keep the gradients of the .NET 9 Fluent theme, which .NET 10 redrew; these are its stroke colours.
        // High contrast draws them in the window text colour. A plain button's hover rim is the control rim, as in .NET 9.
        var rim = hc ? SystemColors.WindowTextBrush : white ? Rim("#18FFFFFF", 0.33, "#12FFFFFF", 1, absolute: true) : Rim("#29000000", 0.025, "#0F000000", 0.075);
        r["ControlElevationBorderBrush"] = r["ButtonBorderBrushPointerOver"] = rim;
        r["AccentControlElevationBorderBrush"] = hc ? rim : Rim(white ? "#23000000" : "#66000000", 0.025, "#14FFFFFF", 0.075);
        r["TextControlElevationBorderBrush"] = hc ? rim : Rim(white ? "#8BFFFFFF" : "#72000000", 0.025, white ? "#12FFFFFF" : "#0F000000", 0.05);
        // The combo box chevron as .NET 9 drew it: secondary text on dark, primary text on light, grey text in high contrast.
        r["ComboBoxDropDownGlyphForeground"] = hc ? SystemColors.GrayTextBrush : Frozen(new SolidColorBrush(C(white ? "#C5FFFFFF" : "#E4000000")));
        r["GlassPanelBrush"] = hc ? r["GlassBrush"] : Frozen(new LinearGradientBrush(
            [new GradientStop(C(white ? "#2EFFFFFF" : "#B3FFFFFF"), 0), new GradientStop(C(white ? "#14FFFFFF" : "#8AFFFFFF"), 1)], new Point(0, 0), new Point(0, 1)));
        r["GlassRimBrush"] = hc ? r["GlassTextBrush"] : Frozen(new LinearGradientBrush(
            [new GradientStop(C(white ? "#99FFFFFF" : "#FFFFFFFF"), 0), new GradientStop(C(white ? "#1FFFFFFF" : "#80FFFFFF"), 0.5), new GradientStop(C(white ? "#40FFFFFF" : "#CCFFFFFF"), 1)], new Point(0, 0), new Point(1, 1)));
        r["GlassButtonBrush"] = hc ? r["GlassBrush"] : Frozen(new LinearGradientBrush(
            [new GradientStop(C(white ? "#40FFFFFF" : "#F0FFFFFF"), 0), new GradientStop(C(white ? "#1AFFFFFF" : "#B3FFFFFF"), 1)], new Point(0, 0), new Point(0, 1)));
        // The selected sidebar item: the selection colours in high contrast, the soft accent under the theme's text otherwise.
        r["NavSelectedBrush"] = hc ? r["AccentFillBrush"] : r["AccentSoftBrush"];
        r["NavSelectedTextBrush"] = hc ? r["AccentTextBrush"] : r["GlassTextBrush"];
    }

    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static Brush Frozen(Brush b) { b.Freeze(); return b; }
    private static void Set(ResourceDictionary r, string key, string hex) => r[key] = Frozen(new SolidColorBrush(C(hex)));

    // From the bottom edge up across the control, or from the top edge down over 3 px when absolute.
    private static Brush Rim(string a, double atA, string b, double atB, bool absolute = false) => Frozen(absolute
        ? new LinearGradientBrush([new GradientStop(C(a), atA), new GradientStop(C(b), atB)], new Point(0, 0), new Point(0, 3)) { MappingMode = BrushMappingMode.Absolute }
        : new LinearGradientBrush([new GradientStop(C(a), atA), new GradientStop(C(b), atB)], new Point(0, 1), new Point(0, 0)));

    private static bool SystemIsDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int v ? v == 0 : true;
    }
}
