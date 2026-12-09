using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Audlet.Tests;

public class GlassStyleTests
{
    private sealed class PressableButton : Button
    {
        public void Press() => IsPressed = true;
    }

    // The pointer is over a button whenever the mouse presses it; input sets this through a key WPF keeps internal.
    private static void Hover(UIElement element) =>
        element.SetValue((DependencyPropertyKey)typeof(UIElement).GetField("IsMouseOverPropertyKey", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!, true);

    // Alpha of the button's centre pixel drawn on nothing, so it is the fill's opacity on a 0-255 scale.
    private static byte CentreAlpha(Button button)
    {
        button.Measure(new Size(80, 32));
        button.Arrange(new Rect(0, 0, 80, 32));
        button.UpdateLayout();
        var bitmap = new RenderTargetBitmap(80, 32, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(button);
        var pixel = new byte[4];
        bitmap.CopyPixels(new Int32Rect(40, 16, 1, 1), pixel, 4, 0);
        return pixel[3];
    }

    // The ring drawn inside a focused library card keeps to the card's rounded corners: the centre line of its stroke,
    // inset by the ring's margin and half its stroke, rounds by the card's radius less that inset.
    [Fact]
    public void TheFocusRingOfALibraryCardFollowsTheCardsCorners() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var book = new Audlet.Models.Book { Id = app.Folder("Dune"), Title = "Dune" };
        app.Store.Library.Books.Add(book);
        var view = new Audlet.Views.LibraryView { DataContext = new Audlet.ViewModels.LibraryViewModel(app.Main, Audlet.ViewModels.Section.Library) };
        AppThread.Layout(view, 1100, 700);

        var card = AppThread.Descendants(view).OfType<Border>().Single(b => b.Focusable && b.DataContext == book);
        var template = (ControlTemplate)card.FocusVisualStyle.Setters.OfType<Setter>().Single(s => s.Property == Control.TemplateProperty).Value;
        var ring = (System.Windows.Shapes.Rectangle)template.LoadContent();
        var inset = ring.Margin.Left + ring.StrokeThickness / 2;
        Assert.Equal((card.CornerRadius.TopLeft - inset, card.CornerRadius.TopLeft - inset), (ring.RadiusX, ring.RadiusY));
        return Task.CompletedTask;
    });

    // A tooltip takes the font of the control it belongs to, and the glyph font of an icon button drew its text as boxes.
    // It shows the font of the window's text instead, as the tooltip of a text button does.
    [Fact]
    public void ATooltipOfAnIconButtonShowsItsTextInTheFontOfTheWindow() => RescanTests.OnUiThread(() =>
    {
        static ResourceDictionary Load(string name) => (ResourceDictionary)Application.LoadComponent(new Uri($"/Audlet;component/Views/{name}.xaml", UriKind.Relative));
        var resources = new ResourceDictionary { MergedDictionaries = { Load("Glass"), Load("Controls") } };
        // An open tooltip lives in a popup WPF makes for it, under the button; this gives it one without opening a window.
        var tip = new ToolTip { Content = "Close" };
        var popup = new Popup();
        typeof(ToolTip).GetField("_parentPopup", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(tip, popup);
        var close = new Button { Style = (Style)resources["CloseButton"], Resources = resources, Content = popup };
        popup.Child = tip;

        Assert.Equal("Segoe MDL2 Assets", close.FontFamily.Source);
        Assert.Equal(SystemFonts.MessageFontFamily.Source, tip.FontFamily.Source);
        return Task.CompletedTask;
    });

    // The Fluent theme of .NET 9 showed the hand over a check box, and .NET 10 shows the arrow.
    [Fact]
    public void ThePointerOverACheckBoxIsTheHand() => RescanTests.OnUiThread(() =>
    {
        var box = new CheckBox { Resources = (ResourceDictionary)Application.LoadComponent(new Uri("/Audlet;component/Views/Controls.xaml", UriKind.Relative)) };
        Assert.Equal(Cursors.Hand, box.Cursor);
        return Task.CompletedTask;
    });

    [Fact]
    public void ThePressedAccentButtonDrawsItsFillAt85Percent() => RescanTests.OnUiThread(() =>
    {
        var glass = (ResourceDictionary)Application.LoadComponent(new Uri("/Audlet;component/Views/Glass.xaml", UriKind.Relative));
        var accent = new PressableButton { Style = (Style)glass["AccentButton"], Resources = { MergedDictionaries = { glass } } };

        Assert.Equal(255, CentreAlpha(accent));
        Hover(accent);
        Assert.Equal(224, CentreAlpha(accent));   // 0.88, the hover look
        accent.Press();
        Assert.Equal(217, CentreAlpha(accent));   // 0.85
        return Task.CompletedTask;
    });
}
