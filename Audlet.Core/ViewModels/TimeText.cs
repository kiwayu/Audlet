using System.Globalization;

namespace Audlet.ViewModels;

public static class TimeText
{
    private const double LongestSec = 1e9;   // about 30 years: a longer remaining time is a damaged length, not a book

    public static string Format(double seconds)
    {
        if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
        var t = TimeSpan.FromSeconds(Math.Round(seconds));
        return t.TotalHours >= 1 ? string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds) : string.Format("{0}:{1:00}", t.Minutes, t.Seconds);
    }

    // How long the rest takes at this speed and the clock time it ends, in the listener's time format:
    // "2 h 14 min left, finishes 23:40". A finish on another day names the day, or the date a week or more away.
    // Nothing left, or a speed that is not a speed, says nothing. The clock time is the one zone shows then.
    public static string Finish(double remainingSec, double speed, DateTime utcNow, TimeZoneInfo zone)
    {
        var left = remainingSec / speed;
        if (!(speed > 0 && left > 0 && left < LongestSec)) return "";
        var minutes = Math.Max(1, (int)Math.Round(left / 60));
        // Added in universal time, as a clock change between now and the finish moves the local time by an hour.
        var now = TimeZoneInfo.ConvertTimeFromUtc(utcNow, zone);
        var at = TimeZoneInfo.ConvertTimeFromUtc(utcNow.AddSeconds(left), zone);
        var day = at.Date == now.Date ? "" : at.Date < now.Date.AddDays(7) ? at.ToString("ddd ", CultureInfo.CurrentCulture) : at.ToString("d", CultureInfo.CurrentCulture) + " ";
        var length = minutes < 60 ? $"{minutes} min" : minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60} min";
        return $"{length} left, finishes {day}{at.ToString("t", CultureInfo.CurrentCulture)}";
    }
}
