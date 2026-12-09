using System.Globalization;
using Audlet.ViewModels;

namespace Audlet.Tests;

// When the rest of the book plays out at the current speed: the time it takes and the clock time it ends, in the
// listener's own time format.
public class TimeTextTests
{
    // A Wednesday evening in London, where December is on UTC; no test depends on this machine's own time zone.
    private static readonly DateTime Evening = new(2026, 12, 9, 21, 26, 0, DateTimeKind.Utc);
    private static readonly TimeZoneInfo London = TimeZoneInfo.FindSystemTimeZoneById("GMT Standard Time");
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Central Europe Standard Time");

    private static string In(string culture, Func<string> format)
    {
        var old = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);   // without this machine's own overrides
        try { return format(); } finally { CultureInfo.CurrentCulture = old; }
    }

    [Theory]
    [InlineData(8040, 1.0, "2 h 14 min left, finishes 23:40")]
    [InlineData(8040, 2.0, "1 h 7 min left, finishes 22:33")]
    [InlineData(8040, 0.5, "4 h 28 min left, finishes Thu 01:54")]
    [InlineData(7200, 1.0, "2 h left, finishes 23:26")]
    [InlineData(600, 1.25, "8 min left, finishes 21:34")]
    [InlineData(20, 1.0, "1 min left, finishes 21:26")]
    [InlineData(3 * 86400, 1.0, "72 h left, finishes Sat 21:26")]
    [InlineData(8 * 86400, 1.0, "192 h left, finishes 17/12/2026 21:26")]
    public void TheRestTakesItsLengthDividedByTheSpeed(double remainingSec, double speed, string expected) =>
        Assert.Equal(expected, In("en-GB", () => TimeText.Finish(remainingSec, speed, Evening, London)));

    [Fact]
    public void TheClockTimeIsInTheListenersFormat() =>
        Assert.Equal("2 h 14 min left, finishes 11:40 PM", In("en-US", () => TimeText.Finish(8040, 1.0, Evening, London)));

    // Three hours from 00:30 in Berlin on the nights the clocks change: forward at 02:00 in March, back at 03:00 in October.
    [Theory]
    [InlineData("2026-03-28T23:30:00Z", "3 h left, finishes 04:30")]
    [InlineData("2026-10-24T22:30:00Z", "3 h left, finishes 02:30")]
    public void TheFinishIsOnTheClockAsItWillBeThenAcrossAChangeOfTheClocks(string utc, string expected) =>
        Assert.Equal(expected, In("en-GB", () => TimeText.Finish(3 * 3600, 1.0, DateTime.Parse(utc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal), Berlin)));

    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(-30, 1.0)]
    [InlineData(double.NaN, 1.0)]
    [InlineData(double.PositiveInfinity, 1.0)]
    [InlineData(600, 0)]
    [InlineData(600, -1.0)]
    [InlineData(-600, -1.0)]
    [InlineData(600, double.NaN)]
    [InlineData(600, double.PositiveInfinity)]
    [InlineData(1e300, 1.0)]
    public void NothingLeftOrASpeedThatIsNoSpeedSaysNothing(double remainingSec, double speed) =>
        Assert.Equal("", TimeText.Finish(remainingSec, speed, Evening, London));
}
