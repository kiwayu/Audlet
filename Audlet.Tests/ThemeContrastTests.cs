using System.Globalization;
using Audlet.Views;

namespace Audlet.Tests;

public class ThemeContrastTests
{
    // A glass panel is white laid over the page, half way between the tints at its top and its foot (ThemeService, GlassPanelBrush).
    private const double DarkPanelWhite = (0x2E + 0x14) / 2.0 / 255, LightPanelWhite = (0xB3 + 0x8A) / 2.0 / 255;

    public static IEnumerable<object[]> Themes => ThemeCatalog.All.Select(t => new object[] { t.Name });

    // Captions, times and authors are muted text, which WCAG AA asks to read at 4.5:1 on the page and on a glass panel.
    // The colour is opaque: WPF draws a see-through text brush lighter than the colour it blends to, so its contrast would be overstated.
    [Theory, MemberData(nameof(Themes))]
    public void MutedTextReadsAtFourAndAHalfToOneOnThePageAndOnAPanel(string name)
    {
        var theme = ThemeCatalog.All.Single(t => t.Name == name);
        Assert.True(theme.Muted.Length == 9 && theme.Muted[1..3] == "FF", $"{name} muted {theme.Muted} is not opaque");
        var white = theme.IsDark ? DarkPanelWhite : LightPanelWhite;
        foreach (var page in new[] { theme.Bg1, theme.Bg2, theme.Bg3 }.Select(Rgb))
            foreach (var surface in new[] { page, page.Select(c => white * 255 + (1 - white) * c).ToArray() })
            {
                var ratio = Contrast(Rgb(theme.Muted), surface);
                Assert.True(ratio >= 4.5, $"{name} muted {theme.Muted} on {string.Join(",", surface.Select(c => (int)Math.Round(c)))}: {ratio:0.00}:1");
            }
    }

    private static double[] Rgb(string argb) => [.. Enumerable.Range(0, 3).Select(i => (double)int.Parse(argb.Substring(3 + 2 * i, 2), NumberStyles.HexNumber))];

    // WCAG 2 relative luminance and contrast ratio.
    private static double Contrast(double[] a, double[] b)
    {
        static double Luminance(double[] c)
        {
            var l = c.Select(v => v / 255).Select(v => v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4)).ToArray();
            return 0.2126 * l[0] + 0.7152 * l[1] + 0.0722 * l[2];
        }
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }
}
