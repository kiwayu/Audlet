namespace Audlet.Tests;

// One running copy per data folder. Each claim runs on a thread of its own, as each copy of the app is a process of its own.
public class SingleInstanceTests
{
    private readonly string _data = Path.Combine(Path.GetTempPath(), "wap-single-" + Guid.NewGuid().ToString("N"));

    // Claims on a new thread and keeps the claim until release is set, then lets go on that same thread.
    private static (Task<SingleInstance?> Claimed, ManualResetEventSlim Release) Hold(string data, TimeSpan wait, Action? onShow = null)
    {
        var release = new ManualResetEventSlim();
        var claimed = new TaskCompletionSource<SingleInstance?>();
        new Thread(() =>
        {
            var claim = SingleInstance.Claim(data, wait);
            if (claim is not null && onShow is not null) claim.OnShowRequested(onShow);
            claimed.SetResult(claim);
            release.Wait();
            claim?.Dispose();
        }) { IsBackground = true }.Start();
        return (claimed.Task, release);
    }

    [Fact]
    public async Task ASecondLaunchOnTheSameDataFolderShowsTheFirstWindowAndDoesNotRun()
    {
        var shown = new ManualResetEventSlim();
        var (first, releaseFirst) = Hold(_data, TimeSpan.Zero, shown.Set);
        Assert.NotNull(await first);

        var (second, releaseSecond) = Hold(_data, TimeSpan.FromMilliseconds(300));

        Assert.Null(await second);
        Assert.True(shown.Wait(TimeSpan.FromSeconds(10)), "the running copy was not asked to show its window");
        releaseFirst.Set(); releaseSecond.Set();
    }

    [Fact]
    public async Task CopiesWithDifferentDataFoldersRunSideBySide()
    {
        var (first, releaseFirst) = Hold(_data, TimeSpan.Zero);
        var (second, releaseSecond) = Hold(_data + "-other", TimeSpan.Zero);

        Assert.NotNull(await first);
        Assert.NotNull(await second);
        releaseFirst.Set(); releaseSecond.Set();
    }

    [Fact]
    public void TheSameFolderWrittenDifferentlyIsTheSameFolder()
    {
        Assert.Equal(SingleInstance.Name(_data), SingleInstance.Name(_data.ToUpperInvariant() + Path.DirectorySeparatorChar));
        Assert.NotEqual(SingleInstance.Name(_data), SingleInstance.Name(_data + "-other"));
    }

    // Restore starts a new copy and then quits; the new copy waits for the old one to let go and carries on in its place.
    [Fact]
    public async Task ALaunchWhileTheRunningCopyIsQuittingCarriesOnOnceItHasQuit()
    {
        ManualResetEventSlim? releaseFirst = null;
        var (first, release) = Hold(_data, TimeSpan.Zero, () => releaseFirst!.Set());
        releaseFirst = release;
        Assert.NotNull(await first);

        var (second, releaseSecond) = Hold(_data, TimeSpan.FromSeconds(30));

        Assert.NotNull(await second);
        releaseSecond.Set();
    }
}
