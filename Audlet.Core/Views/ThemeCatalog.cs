namespace Audlet.Views;

// A theme is a background gradient plus the tints the glass panels sit on. Colours are ARGB hex.
public sealed record Theme(string Name, bool IsDark, string Bg1, string Bg2, string Bg3, string Text, string Muted, string Accent, string AccentText);

public static class ThemeCatalog
{
    public const string System = "System";

    public static readonly Theme DarkGlass = new("Dark glass", true, "#FF141826", "#FF1C2333", "#FF23203A", "#FFFFFFFF", "#FFE6E6E6", "#FFFFFFFF", "#FF202020");
    public static readonly Theme LightGlass = new("Light glass", false, "#FFE9EDF5", "#FFDCE3F0", "#FFE6DDF2", "#FF1A1A1A", "#FF646464", "#FF1A1A1A", "#FFFFFFFF");

    public static readonly IReadOnlyList<Theme> All =
    [
        DarkGlass,
        LightGlass,
        new("Catppuccin Mocha", true, "#FF11111B", "#FF1E1E2E", "#FF2A2440", "#FFCDD6F4", "#FFA8AFC9", "#FFCBA6F7", "#FF1E1E2E"),
        new("Catppuccin Latte", false, "#FFE6E9EF", "#FFEFF1F5", "#FFE9E0F5", "#FF4C4F69", "#FF616478", "#FF8839EF", "#FFFFFFFF"),
        new("Nord", true, "#FF242933", "#FF2E3440", "#FF3B4252", "#FFECEFF4", "#FFCBD2DD", "#FF88C0D0", "#FF2E3440"),
        new("Dracula", true, "#FF21222C", "#FF282A36", "#FF383A59", "#FFF8F8F2", "#FFC4CAE1", "#FFBD93F9", "#FF282A36"),
        new("Tokyo Night", true, "#FF16161E", "#FF1A1B26", "#FF24283B", "#FFC0CAF5", "#FFAAB0CC", "#FF7AA2F7", "#FF1A1B26"),
        new("Rose Pine", true, "#FF191724", "#FF1F1D2E", "#FF2E2540", "#FFE0DEF4", "#FFB3B0C4", "#FFEBBCBA", "#FF191724"),
        new("Gruvbox Dark", true, "#FF1D2021", "#FF282828", "#FF3C3836", "#FFEBDBB2", "#FFCDC5B9", "#FFFABD2F", "#FF282828"),
        new("Solarized Dark", true, "#FF002B36", "#FF073642", "#FF0B3E4A", "#FFEEE8D5", "#FFBCC5C5", "#FF268BD2", "#FF001F27"),
    ];

    public static IReadOnlyList<string> Names { get; } = [System, .. All.Select(t => t.Name)];

    public static Theme Resolve(string? name, bool systemIsDark) =>
        All.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        ?? (systemIsDark ? DarkGlass : LightGlass);
}
