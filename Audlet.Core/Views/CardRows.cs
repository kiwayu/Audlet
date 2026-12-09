namespace Audlet.Views;

// Row arithmetic for the library's card grid, which creates only the cards near the visible part of the list.
// A row is as tall as its tallest card, as in WrapPanel, so with every card's height known each row lies exactly
// where WrapPanel would put it. An item that spans, such as a group's heading, takes a row of its own.
public sealed class CardRows
{
    private double[] _height = [];   // per row
    private double[] _top = [0];     // per row, then the total
    private int[] _first = [0];      // per row its first item, then the item count
    private int[] _row = [];         // per item
    private readonly List<int> _starts = [];   // the rows' first items while Reset counts them

    public int Columns { get; private set; }
    public int Count => _height.Length;

    // As many slots as fit, as WrapPanel wraps: n slots fit when n * slot <= width. Never fewer than one.
    public static int ColumnsFor(double width, double slot) =>
        double.IsPositiveInfinity(width) ? int.MaxValue : Math.Max(1, (int)Math.Floor(width / slot + 1e-9));

    // heights[i]: the height of the i-th item; spans(i): whether it takes a whole row. Cards fill rows of `columns`, and
    // the cards after an item that spans start a new row.
    // The arrays are kept while their length stays: the list is laid out at every scroll step, and from about 10,600 items
    // a new array of them would be a large object, which only a full collection frees.
    public void Reset(IReadOnlyList<double> heights, int columns, Func<int, bool>? spans = null)
    {
        Columns = columns;
        _starts.Clear();
        _row = Sized(_row, heights.Count);
        for (var i = 0; i < heights.Count; i++)
        {
            var wide = spans?.Invoke(i) == true;
            if (_starts.Count == 0 || wide || i - _starts[^1] == columns || spans?.Invoke(_starts[^1]) == true) _starts.Add(i);
            _row[i] = _starts.Count - 1;
        }
        _starts.Add(heights.Count);
        _first = Sized(_first, _starts.Count);
        _starts.CopyTo(_first);
        _height = Sized(_height, _first.Length - 1);
        Array.Clear(_height);
        for (var i = 0; i < heights.Count; i++) _height[_row[i]] = Math.Max(_height[_row[i]], heights[i]);
        _top = Sized(_top, _first.Length);   // _top[0] stays 0
        for (var r = 0; r < Count; r++) _top[r + 1] = _top[r] + _height[r];
    }

    private static T[] Sized<T>(T[] array, int length) => array.Length == length ? array : new T[length];

    public double Height(int row) => _height[row];
    public double Top(int row) => _top[row];
    public double Total => _top[Count];
    public int Row(int item) => _row[item];
    public int Column(int item) => item - _first[_row[item]];

    // The first item of a row; of row Count, the number of items.
    public int FirstItem(int row) => _first[row];

    // The rows that overlap [from, to); Last is below First when none do.
    public (int First, int Last) Overlapping(double from, double to)
    {
        int first = Count, last = -1;
        for (var r = 0; r < Count && _top[r] < to; r++)
            if (_top[r + 1] > from) { first = Math.Min(first, r); last = r; }
        return (first, last);
    }

    // The item a row up (-1) or down (+1), in the same column or the last of a shorter row; null at the top or bottom.
    public int? Vertical(int item, int step)
    {
        var row = _row[item] + step;
        return row < 0 || row >= Count ? null : Math.Min(_first[row] + Column(item), _first[row + 1] - 1);
    }

    // The item to the left (-1) or right (+1) in the same row; null at its ends.
    public int? Horizontal(int item, int step)
    {
        var next = item + step;
        return next >= 0 && next < _row.Length && _row[next] == _row[item] ? next : null;
    }
}
