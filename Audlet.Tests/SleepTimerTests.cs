using System.Windows.Automation;
using System.Windows.Controls;
using Audlet.Models;
using Audlet.Player;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

public class SleepTimerTests
{
    private static readonly DateTime T0 = new(2026, 9, 20, 22, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void CountsDownAndExpires()
    {
        var t = new SleepTimer { Fadeout = true };
        t.Start(TimeSpan.FromMinutes(5), T0);
        Assert.True(t.IsRunning);
        Assert.Equal(TimeSpan.FromMinutes(3), t.Remaining(T0.AddMinutes(2)));
        Assert.Equal(1.0, t.VolumeFor(T0.AddMinutes(3)));
        Assert.Equal(0.5, t.VolumeFor(T0.AddMinutes(4).AddSeconds(30)), 3);
        Assert.False(t.Expired(T0.AddMinutes(4).AddSeconds(59)));
        Assert.True(t.Expired(T0.AddMinutes(5)));
    }

    [Fact]
    public void ResetRestartsTheSameDuration()
    {
        var t = new SleepTimer();
        t.Start(TimeSpan.FromMinutes(10), T0);
        t.Reset(T0.AddMinutes(8));
        Assert.Equal(TimeSpan.FromMinutes(10), t.Remaining(T0.AddMinutes(8)));
    }

    [Fact]
    public void NoFadeoutKeepsFullVolume()
    {
        var t = new SleepTimer { Fadeout = false };
        t.Start(TimeSpan.FromMinutes(1), T0);
        Assert.Equal(1.0, t.VolumeFor(T0.AddSeconds(59)));
    }

    [Theory]
    [InlineData(22, 0, 6, 0, 23, 30, true)]
    [InlineData(22, 0, 6, 0, 3, 0, true)]
    [InlineData(22, 0, 6, 0, 12, 0, false)]
    [InlineData(9, 0, 17, 0, 12, 0, true)]
    [InlineData(9, 0, 17, 0, 18, 0, false)]
    public void ScheduleWindowHandlesMidnight(int fh, int fm, int th, int tm, int h, int m, bool expected)
    {
        var s = new SleepSchedule { Enabled = true, FromTime = new TimeOnly(fh, fm), ToTime = new TimeOnly(th, tm) };
        Assert.Equal(expected, s.Contains(new TimeOnly(h, m)));
    }

    // The times only count while the schedule is on, so in Settings they take input only then.
    [Fact]
    public void TheScheduleTimesInSettingsTakeInputOnlyWhileTheScheduleIsOn() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var view = new SettingsView { DataContext = new SettingsViewModel(app.Main) };
        AppThread.Layout(view, 1000, 2700);
        var all = AppThread.Descendants(view).ToList();
        var schedule = all.OfType<CheckBox>().Single(c => AutomationProperties.GetName(c) == "Start automatically on a schedule");
        var times = all.OfType<TextBox>().Where(t => AutomationProperties.GetName(t) is "From (HH:mm)" or "To (HH:mm)").ToList();

        Assert.Equal(2, times.Count);
        Assert.False(schedule.IsChecked);
        Assert.All(times, t => Assert.False(t.IsEnabled));
        schedule.IsChecked = true;
        Assert.All(times, t => Assert.True(t.IsEnabled));
        return Task.CompletedTask;
    });
}
