using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Audlet.Library;

namespace Audlet.Views;

// Lays out equal-width cards as WrapPanel does, but creates only the cards in and near the visible part of the
// ScrollViewer around the list, so a large library costs about as much as a screenful of books. A group's heading
// takes the width of the list, on a row of its own, and so does every item of a list of rows.
public sealed class CardPanel : VirtualizingPanel
{
    // Every item a row of its own, as in a list, rather than cards side by side.
    public bool Rows { get; set; }

    private readonly CardRows _rows = new();
    private readonly double[] _newHeight = new double[2];   // a new book's and a new heading's height: each kind has one layout (see their templates)
    private bool[] _heading = [];   // per item, read again when the items change rather than at every scroll
    private double[] _heights = [];   // per item, kept from one layout to the next as CardRows keeps its arrays
    private ScrollViewer? _scroller;
    private double _slot;

    // Raised before cards are created, with the items of their rows and of one more row on each side, so slow work
    // for them (decoding covers) can start early.
    public event Action<IReadOnlyList<object>>? Upcoming;

    public CardPanel() => Unloaded += (_, _) => { if (_scroller is not null) _scroller.ScrollChanged -= OnScroll; _scroller = null; };

    private void OnScroll(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource == _scroller && (e.VerticalChange != 0 || e.ViewportHeightChange != 0)) InvalidateMeasure();
    }

    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
    {
        if (args.Action is NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace or NotifyCollectionChangedAction.Move)
            RemoveInternalChildRange(args.Position.Index, args.ItemUICount);
        _heading = [];
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size available)
    {
        var children = InternalChildren;   // creates the item container generator on first use
        var items = ItemsControl.GetItemsOwner(this)?.Items;
        var count = items?.Count ?? 0;
        if (_scroller is null && FindScroller() is { } scroller) { _scroller = scroller; scroller.ScrollChanged += OnScroll; }
        if (count == 0) { Clear(0, 0); _rows.Reset([], 1); return default; }
        if (_heading.Length != count) _heading = Enumerable.Range(0, count).Select(i => items![i] is GroupHeading).ToArray();
        var constraint = new Size(available.Width, double.PositiveInfinity);
        var heights = Heights(count, constraint);
        if (_slot == 0 && !Rows && Array.IndexOf(_heading, false) is >= 0 and var card) _slot = Container(card).DesiredSize.Width;
        var columns = _slot == 0 ? 1 : Math.Min(count, CardRows.ColumnsFor(available.Width, _slot));
        _rows.Reset(heights, columns, Spans);

        // Half a screen above and below the visible part is created too, so scrolling reveals cards that already exist.
        var viewport = _scroller is { ViewportHeight: > 0 } s ? s.ViewportHeight : Window.GetWindow(this) is { Height: > 0 } w ? w.Height : 1080;
        var offset = _scroller?.VerticalOffset ?? 0;
        var (first, last) = _rows.Overlapping(offset - viewport / 2, offset + viewport * 1.5);
        var start = _rows.FirstItem(Math.Min(first, _rows.Count));
        var end = _rows.FirstItem(Math.Max(first, last + 1));
        if (Upcoming is { } upcoming && start < end)
        {
            var from = _rows.FirstItem(Math.Max(0, first - 1));
            upcoming(Enumerable.Range(from, _rows.FirstItem(Math.Min(_rows.Count, last + 2)) - from).Select(i => items![i]).ToList());
        }
        Create(start, end, constraint);
        Clear(start, end);
        _rows.Reset(Heights(count, constraint), columns, Spans);   // with the cards just made, and without those just removed
        return new Size(columns * _slot, _rows.Total);
    }

    private bool Spans(int item) => Rows || _heading[item];

    // The item an arrow key moves to from an item: a row up or down, or along its row; null at an edge.
    public int? Step(int item, Key key) => key switch
    {
        Key.Up => _rows.Vertical(item, -1),
        Key.Down => _rows.Vertical(item, +1),
        Key.Left => _rows.Horizontal(item, -1),
        Key.Right => _rows.Horizontal(item, +1),
        _ => null,
    };

    // Each item's height. A card or heading that exists is as tall as it measured; any other will be as tall as a new one
    // of its kind, measured once on one made for that.
    private double[] Heights(int count, Size constraint)
    {
        if (_heights.Length == count) Array.Clear(_heights); else _heights = new double[count];
        var heights = _heights;
        var generator = ItemContainerGenerator;
        for (var c = 0; c < InternalChildren.Count; c++)
            if (generator.IndexFromGeneratorPosition(new GeneratorPosition(c, 0)) is >= 0 and var item) heights[item] = InternalChildren[c].DesiredSize.Height;
        for (var i = 0; i < count; i++)
        {
            if (heights[i] > 0) continue;
            var kind = _heading[i] ? 1 : 0;
            if (_newHeight[kind] == 0) { Create(i, i + 1, constraint); _newHeight[kind] = Container(i).DesiredSize.Height; }
            heights[i] = _newHeight[kind];
        }
        return heights;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var generator = ItemContainerGenerator;
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var item = generator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));
            var row = _rows.Row(item);
            var child = InternalChildren[i];
            child.Arrange(Spans(item) ? new Rect(0, _rows.Top(row), finalSize.Width, _rows.Height(row))
                : new Rect(_rows.Column(item) * _slot, _rows.Top(row), child.DesiredSize.Width, _rows.Height(row)));
        }
        return finalSize;
    }

    private ScrollViewer? FindScroller()
    {
        DependencyObject? d = this;
        while (d is not null and not ScrollViewer) d = VisualTreeHelper.GetParent(d);
        return d as ScrollViewer;
    }

    private UIElement Container(int item)
    {
        var position = ItemContainerGenerator.GeneratorPositionFromIndex(item);
        return InternalChildren[position.Index];
    }

    // Creates and measures the containers for items [start, end), keeping InternalChildren in item order.
    private void Create(int start, int end, Size constraint)
    {
        if (start >= end) return;
        var generator = ItemContainerGenerator;
        var position = generator.GeneratorPositionFromIndex(start);
        var index = position.Offset == 0 ? position.Index : position.Index + 1;
        using (generator.StartAt(position, GeneratorDirection.Forward, true))
        {
            for (var i = start; i < end; i++, index++)
            {
                var child = (UIElement)generator.GenerateNext(out var isNew);
                if (isNew)
                {
                    if (index >= InternalChildren.Count) AddInternalChild(child); else InsertInternalChild(index, child);
                    generator.PrepareItemContainer(child);
                }
                child.Measure(constraint);
            }
        }
    }

    // Removes the containers of items outside [start, end), except the card with keyboard focus, as VirtualizingStackPanel
    // keeps the focused item: removing it would take focus away.
    private void Clear(int start, int end)
    {
        var generator = ItemContainerGenerator;
        for (var i = InternalChildren.Count - 1; i >= 0; i--)
        {
            var position = new GeneratorPosition(i, 0);
            var item = generator.IndexFromGeneratorPosition(position);
            if (item >= start && item < end || InternalChildren[i].IsKeyboardFocusWithin) continue;
            generator.Remove(position, 1);
            RemoveInternalChildRange(i, 1);
        }
    }
}
