using System.Windows;
using System.Windows.Controls;

namespace Audlet.Views;

// A page's heading, its first child, on the left and the controls after it on the right, on one line when they fit beside
// each other, as in a Grid of a star column and auto ones. When they do not, the controls wrap onto lines right-aligned
// under each other, the lower lines full, and the heading shares the top line when it fits there, else takes one above.
public sealed class HeaderPanel : Panel
{
    private const double Gap = 12;   // between lines, and at least between the heading and a control beside it
    private readonly List<int> _starts = [];   // the child each line starts with

    protected override Size MeasureOverride(Size available)
    {
        foreach (UIElement child in InternalChildren) child.Measure(new Size(double.PositiveInfinity, available.Height));
        _starts.Clear();
        var count = InternalChildren.Count;
        if (count == 0) return default;
        var to = count;
        for (var from = count - 1; from >= 1; from--)
            if (from + 1 < to && LineWidth(from, to) > available.Width) { _starts.Insert(0, from + 1); to = from + 1; }
        _starts.Insert(0, 1);
        if (count == 1 || Width(0) + Gap + LineWidth(1, _starts.Count > 1 ? _starts[1] : count) <= available.Width) _starts[0] = 0;
        else _starts.Insert(0, 0);
        var height = Lines().Sum(l => l.Height) + Gap * (_starts.Count - 1);
        return new Size(double.IsPositiveInfinity(available.Width) ? LineWidth(0, count) : available.Width, height);
    }

    // A line of children [from, to) ends with its last control, whatever margin that keeps from the next.
    private double LineWidth(int from, int to) => Enumerable.Range(from, to - from).Sum(Width) - TrailingMargin(to - 1);

    protected override Size ArrangeOverride(Size size)
    {
        var top = 0.0;
        foreach (var (from, to, height) in Lines())
        {
            var right = size.Width + TrailingMargin(to - 1);
            for (var i = to - 1; i > 0 && i >= from; i--)
            {
                right -= Width(i);
                InternalChildren[i].Arrange(new Rect(right, top, Width(i), height));
            }
            if (from == 0) InternalChildren[0].Arrange(new Rect(0, top, Math.Max(0, right), height));
            top += height + Gap;
        }
        return size;
    }

    private double Width(int child) => InternalChildren[child].DesiredSize.Width;
    private double TrailingMargin(int child) => (InternalChildren[child] as FrameworkElement)?.Margin.Right ?? 0;

    // Each line's children [From, To) and its height, the tallest of them.
    private IEnumerable<(int From, int To, double Height)> Lines() => _starts.Select((from, n) =>
    {
        var to = n + 1 < _starts.Count ? _starts[n + 1] : InternalChildren.Count;
        return (from, to, Enumerable.Range(from, to - from).Max(i => InternalChildren[i].DesiredSize.Height));
    });
}
