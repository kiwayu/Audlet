using System.Globalization;
using Audlet.Data;
using Audlet.Models;
using Audlet.Player;

namespace Audlet.Tests;

// Windows set to Thai counts years in the Buddhist era (2026 is 2569). Dates Audlet stores or names files by stay
// Gregorian, so they read the same whatever the system calendar.
public class ThaiCalendarTests : IDisposable
{
    private static readonly DateTime Noon = new(2026, 12, 3, 12, 0, 0, DateTimeKind.Local);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-thai-" + Guid.NewGuid().ToString("N"));

    public ThaiCalendarTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    private static void InThai(Action action)
    {
        var old = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("th-TH");
        try { action(); } finally { CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public void ListeningIsCountedOnGregorianDaysAndMonths()
    {
        var stats = new StatsFile();
        InThai(() =>
        {
            var clock = new ListeningStats();
            clock.Restart(Noon.ToUniversalTime());
            clock.Add(new Book { Id = "b" }, stats, Noon.ToUniversalTime().AddSeconds(3));
        });

        Assert.Equal("2026-12", Assert.Single(stats.Months).Month);
        Assert.Equal("2026-12-03", Assert.Single(stats.Days).Day);
    }

    // A file written under an English Windows reads the same under a Thai one.
    [Fact]
    public void TheStatisticsPageReadsDaysWrittenUnderAnyCalendar()
    {
        var stats = new StatsFile { Days = [new DayStats { Day = "2026-12-02", ListenedSec = 600 }, new DayStats { Day = "2026-12-03", ListenedSec = 300 }] };
        StatsSummary? summary = null;

        InThai(() => summary = StatsSummary.Compute(stats, [], Noon.Date));

        Assert.Equal(2, summary!.StreakDays);
        Assert.Equal(("2026-12-03", 300L), (summary.LastDays[^1].Day, summary.LastDays[^1].ListenedSec));
    }

    [Fact]
    public void DailyBackupsAreNamedByTheGregorianDate()
    {
        var second = Directory.CreateDirectory(Path.Combine(_dir, "synced")).FullName;
        File.WriteAllText(Path.Combine(_dir, "library.json"), "{}");

        InThai(() => Backup.Daily(_dir, Noon.Date, second));

        Assert.True(Directory.Exists(Path.Combine(Backup.DailyFolder(_dir), "2026-12-03")));
        Assert.True(File.Exists(Path.Combine(second, "Audlet-backup-2026-12-03.zip")));
    }

    [Fact]
    public void TheCopyRestoreKeepsIsNamedByTheGregorianDate()
    {
        File.WriteAllText(Path.Combine(_dir, "library.json"), "{}");
        var zip = Path.Combine(_dir, "backup.zip");
        Backup.Create(_dir, zip);

        InThai(() => Backup.Restore(_dir, zip));

        var kept = Path.GetFileName(Directory.GetDirectories(Backup.DailyFolder(_dir)).Single());
        Assert.StartsWith(DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "-before-restore-", kept);
    }

    // Audlet 1.2.0 under a Thai Windows named its backups 2569-...; those read as dates years ahead. They are kept, and
    // the new ones beside them are not pruned in their place.
    [Fact]
    public void BackupsNamedInTheBuddhistEraByAnEarlierVersionDoNotCrowdOutNewOnes()
    {
        File.WriteAllText(Path.Combine(_dir, "library.json"), "{}");
        var second = Directory.CreateDirectory(Path.Combine(_dir, "synced")).FullName;
        for (var i = 1; i <= 7; i++)
        {
            Directory.CreateDirectory(Path.Combine(Backup.DailyFolder(_dir), "2569-11-" + i.ToString("00")));
            File.WriteAllText(Path.Combine(second, "Audlet-backup-2569-11-" + i.ToString("00") + ".zip"), "");
        }

        InThai(() => { for (var d = 1; d <= 3; d++) Backup.Daily(_dir, new DateTime(2026, 12, d), second); });

        var folders = Directory.GetDirectories(Backup.DailyFolder(_dir)).Select(Path.GetFileName).ToList();
        Assert.Contains("2026-12-01", folders);
        Assert.Contains("2026-12-03", folders);
        Assert.Equal(10, folders.Count);
        Assert.Equal(10, Directory.GetFiles(second, "*.zip").Length);
    }

    // The days and months 1.2.0 wrote as 2569 count again under 2026, added to any listening already there, and loading
    // the file again changes nothing more.
    [Fact]
    public void ListeningDaysAndMonthsWrittenInTheBuddhistEraMoveToTheirGregorianDates()
    {
        File.WriteAllText(Path.Combine(_dir, "stats.json"), """
            { "months": [ { "month": "2569-12", "listenedSec": 300 }, { "month": "2026-12", "listenedSec": 600 } ],
              "days": [ { "day": "2569-12-02", "listenedSec": 100 }, { "day": "2569-12-03", "listenedSec": 200 }, { "day": "2026-12-03", "listenedSec": 600 } ] }
            """);
        StatsFile? stats = null;

        InThai(() =>
        {
            var store = new AppStore(_dir);
            store.Load();
            store.SaveNow();
            var again = new AppStore(_dir);
            again.Load();
            stats = again.Stats;
        });

        Assert.Equal([("2026-12", 900L)], stats!.Months.Select(m => (m.Month, m.ListenedSec)));
        Assert.Equal([("2026-12-02", 100L), ("2026-12-03", 800L)], stats.Days.Select(d => (d.Day, d.ListenedSec)).Order());
    }
}
