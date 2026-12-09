using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Audlet.Views;

namespace Audlet.Tests;

// Windows high contrast: the app draws in the colours the user picked for Windows, whatever its theme. Each test paints
// with the flag set, so it runs without switching Windows to high contrast; the expected colours are Windows' own.
public class HighContrastTests
{
    private static ResourceDictionary Load(string uri) => (ResourceDictionary)Application.LoadComponent(new Uri(uri, UriKind.Relative));

    private static ResourceDictionary Painted(ResourceDictionary under, Theme theme, bool hc)
    {
        var r = new ResourceDictionary { MergedDictionaries = { under } };
        ThemeService.Paint(r, theme, hc);
        return r;
    }

    private static Color PixelAt(FrameworkElement element, int x, int y, int width = 120, int height = 40)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var p = new byte[4];
        bitmap.CopyPixels(new Int32Rect(x, y, 1, 1), p, 4, 0);
        return Color.FromArgb(p[3], p[2], p[1], p[0]);
    }

    private static Color Fill(object brush) => PixelAt(new Border { Background = (Brush)brush }, 10, 10);

    // The colour of the label the control draws, after PixelAt has laid it out.
    private static string TextColour(FrameworkElement element) => AppThread.Descendants(element).OfType<TextBlock>().Single().Foreground.ToString();

    [Fact]
    public void EveryThemeDrawsTheWindowItsTextAndItsAccentInTheWindowsColours() => RescanTests.OnUiThread(() =>
    {
        var glass = Load("/Audlet;component/Views/Glass.xaml");
        foreach (var theme in ThemeCatalog.All)
        {
            var r = Painted(glass, theme, hc: true);
            foreach (var key in (string[])["BackgroundBrush", "GlassPanelBrush", "GlassButtonBrush", "GlassBrush"])
                Assert.True(SystemColors.WindowColor == Fill(r[key]), $"{theme.Name} {key}");
            // Secondary text too: the window text is the one colour Windows promises is readable on the window.
            foreach (var key in (string[])["GlassTextBrush", "GlassMutedBrush", "GlassRimBrush"])
                Assert.True(SystemColors.WindowTextColor == Fill(r[key]), $"{theme.Name} {key}");
            Assert.Equal(SystemColors.HighlightColor, Fill(r["AccentFillBrush"]));
            Assert.Equal(SystemColors.HighlightTextColor, Fill(r["AccentTextBrush"]));
        }
        return Task.CompletedTask;
    });

    // The Now Playing tabs are toggle buttons; the checked one showed the theme's accent, which on a light theme under
    // High Contrast Black is as black as the unchecked ones.
    [Fact]
    public void TheCheckedTabIsDrawnInTheSelectionColours() => RescanTests.OnUiThread(() =>
    {
        var fluent = Load("/PresentationFramework.Fluent;component/Themes/Fluent.HC.xaml");
        var r = Painted(fluent, ThemeCatalog.LightGlass, hc: true);
        var tab = new ToggleButton { Style = (Style)r[typeof(ToggleButton)], Resources = r, Content = "Chapters", IsChecked = true };

        Assert.Equal(SystemColors.HighlightColor, PixelAt(tab, 4, 20));
        Assert.Equal(SystemColors.HighlightTextColor.ToString(), TextColour(tab));
        tab.IsChecked = false;
        Assert.Equal(SystemColors.WindowColor, PixelAt(tab, 4, 20));
        return Task.CompletedTask;
    });

    [Fact]
    public void TheSelectedSidebarItemIsDrawnInTheSelectionColours() => RescanTests.OnUiThread(() =>
    {
        var r = Painted(Load("/Audlet;component/Views/Glass.xaml"), ThemeCatalog.LightGlass, hc: true);
        var item = new ListBoxItem { Style = (Style)r["NavItem"], Resources = r, Content = "Settings", IsSelected = true };

        Assert.Equal(SystemColors.HighlightColor, PixelAt(item, 6, 20));
        Assert.Equal(SystemColors.HighlightTextColor.ToString(), TextColour(item));
        return Task.CompletedTask;
    });

    // Windows' word that a preference changed can come before WPF has read the high contrast flag again, and the palette
    // painted then is the old one. WPF's own word that the flag changed comes after it has, so the palette follows that too.
    [Fact]
    public void ThePaletteIsPaintedAgainWhenWpfSaysHighContrastChanged()
    {
        var field = typeof(SystemParameters).GetField("StaticPropertyChanged", BindingFlags.NonPublic | BindingFlags.Static)!;
        Delegate[] Handlers() => ((Delegate?)field.GetValue(null))?.GetInvocationList() ?? [];
        var others = Handlers();
        var painted = 0;
        ThemeService.WhenSystemChanges(() => painted++);
        // Raised to the handler just added only, as WPF raises it to every handler when the flag changes.
        var raise = (PropertyChangedEventHandler)Handlers().Except(others).Single();

        raise(null, new PropertyChangedEventArgs(nameof(SystemParameters.HighContrast)));
        Assert.Equal(1, painted);
        raise(null, new PropertyChangedEventArgs(nameof(SystemParameters.WorkArea)));
        Assert.Equal(1, painted);
    }

    // Without high contrast the selected sidebar item keeps the theme's soft accent under the theme's text.
    [Fact]
    public void WithoutHighContrastTheSelectedSidebarItemKeepsTheThemesLook() => RescanTests.OnUiThread(() =>
    {
        foreach (var theme in ThemeCatalog.All)
        {
            var r = Painted(Load("/Audlet;component/Views/Glass.xaml"), theme, hc: false);
            var item = new ListBoxItem { Style = (Style)r["NavItem"], Resources = r, Content = "Settings", IsSelected = true };

            Assert.Equal(Fill(r["AccentSoftBrush"]), PixelAt(item, 6, 20));
            Assert.Equal(theme.Text, TextColour(item));
        }
        return Task.CompletedTask;
    });
}
