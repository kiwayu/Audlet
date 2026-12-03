namespace Audlet.Models;

public sealed class MonthStats
{
    public required string Month { get; set; }   // "2026-09"
    public long ListenedSec { get; set; }
}

public sealed class DayStats
{
    public required string Day { get; set; }   // "2026-09-20"
    public long ListenedSec { get; set; }
}

public sealed class StatsFile
{
    public List<MonthStats> Months { get; set; } = [];
    public List<DayStats> Days { get; set; } = [];

    // A copy with lists of its own, to be written out while the UI thread goes on adding days and months.
    public StatsFile Copy() => new() { Months = [.. Months], Days = [.. Days] };

    // Audlet 1.2.0 under a Thai Windows wrote days and months in the Buddhist era, 543 years ahead (2569-12-03 for
    // 2026-12-03). A year more than 400 ahead can only be one of those; it moves back and adds to the day or month there.
    public void MoveBuddhistYears(int thisYear)
    {
        string Gregorian(string key) =>
            key.Length >= 4 && int.TryParse(key.AsSpan(0, 4), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var year) && year > thisYear + 400
                ? (year - 543).ToString("0000", System.Globalization.CultureInfo.InvariantCulture) + key[4..] : key;
        Months = Months.GroupBy(m => Gregorian(m.Month)).Select(g => new MonthStats { Month = g.Key, ListenedSec = g.Sum(m => m.ListenedSec) }).ToList();
        Days = Days.GroupBy(d => Gregorian(d.Day)).Select(g => new DayStats { Day = g.Key, ListenedSec = g.Sum(d => d.ListenedSec) }).ToList();
    }
}

public sealed class LibraryFile
{
    public List<Book> Books { get; set; } = [];
}
