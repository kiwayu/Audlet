using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Audlet.Views;

namespace Audlet.Tests;

// A keyboard resize of the Now Playing panels is kept, as a drag is, and only a resize is.
public class PanelWidthKeysTests
{
    // As in Now Playing: two star columns either side of the splitter, here 300 and 600 px.
    private static (GridSplitter Splitter, List<double> Saved) Panels()
    {
        var left = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
        var right = new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) };
        var splitter = new GridSplitter { Width = 24, HorizontalAlignment = HorizontalAlignment.Center };
        Grid.SetColumn(splitter, 1);
        var grid = new Grid { ColumnDefinitions = { left, new ColumnDefinition { Width = GridLength.Auto }, right }, Children = { splitter } };
        grid.Measure(new Size(924, 400));
        grid.Arrange(new Rect(0, 0, 924, 400));
        var saved = new List<double>();
        NowPlayingView.SaveOnKeys(splitter, left, right, saved.Add);
        return (splitter, saved);
    }

    // A key press as the keyboard routes it to the focused splitter: the preview, then the key down, sharing their arguments.
    private static KeyEventArgs Press(UIElement target, Key key, bool takenAsShortcut = false)
    {
        var press = SeekKeysTests.Press(key);
        press.RoutedEvent = Keyboard.PreviewKeyDownEvent;
        press.Handled = takenAsShortcut;   // as the window's preview handler leaves a key it ran as a shortcut
        target.RaiseEvent(press);
        press.RoutedEvent = Keyboard.KeyDownEvent;
        target.RaiseEvent(press);
        return press;
    }

    [Theory]
    [InlineData(Key.Left, 290.0 / 900)]
    [InlineData(Key.Right, 310.0 / 900)]
    public void AKeyboardResizeSavesTheNewShare(Key key, double share) => RescanTests.OnUiThread(() =>
    {
        var (splitter, saved) = Panels();
        var dragged = false;
        splitter.DragCompleted += (_, _) => dragged = true;

        var press = Press(splitter, key);

        Assert.True(press.Handled);   // the splitter moved by its 10 px step
        Assert.False(dragged);   // which is why the drag's save never ran
        Assert.Equal(share, Assert.Single(saved), 6);
        return Task.CompletedTask;
    });

    // The splitter takes Up and Down but moves only sideways; a key run as a shortcut never moves it.
    [Theory]
    [InlineData(Key.Up, false)]
    [InlineData(Key.Down, false)]
    [InlineData(Key.Left, true)]
    public void AKeyThatMovesNothingSavesNothing(Key key, bool takenAsShortcut) => RescanTests.OnUiThread(() =>
    {
        var (splitter, saved) = Panels();

        Press(splitter, key, takenAsShortcut);

        Assert.Empty(saved);
        return Task.CompletedTask;
    });
}
