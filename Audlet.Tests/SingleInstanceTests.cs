using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Audlet.Tests;

// One running copy per data folder. Each claim runs on a thread of its own, as each copy of the app is a process of its own.
public class SingleInstanceTests
{
    private readonly string _data = Path.Combine(Path.GetTempPath(), "wap-single-" + Guid.NewGuid().ToString("N"));

    // Claims on a new thread and keeps the claim until release is set, then lets go on that same thread. With open, the
    // claim takes the paths later launches hand over, after listenAfter.
    private static (Task<SingleInstance?> Claimed, ManualResetEventSlim Release) Hold(string data, TimeSpan wait, string[]? paths = null,
        Func<string[], bool>? open = null, TimeSpan listenAfter = default)
    {
        var release = new ManualResetEventSlim();
        var claimed = new TaskCompletionSource<SingleInstance?>();
        new Thread(() =>
        {
            var claim = SingleInstance.Claim(data, wait, paths ?? []);
            claimed.SetResult(claim);
            Thread.Sleep(listenAfter);
            if (claim is not null && open is not null) claim.OnOpenRequested(open);
            release.Wait();
            claim?.Dispose();
        }) { IsBackground = true }.Start();
        return (claimed.Task, release);
    }

    [Fact]
    public async Task ASecondLaunchHandsItsFilesToTheRunningCopyAndEndsAtOnce()
    {
        var handed = new BlockingCollection<string[]>();
        var (first, releaseFirst) = Hold(_data, TimeSpan.Zero, open: p => { handed.Add(p); return true; });
        Assert.NotNull(await first);

        var time = Stopwatch.StartNew();
        var (second, releaseSecond) = Hold(_data, TimeSpan.FromSeconds(30), ["C:\\Books\\Ünïcödé 書\\01 \"a\".mp3", @"C:\Books\Dune"]);

        Assert.Null(await second);
        Assert.True(time.Elapsed < TimeSpan.FromSeconds(10), $"the launch waited {time.Elapsed} after the running copy took its files");
        Assert.True(handed.TryTake(out var paths, TimeSpan.FromSeconds(10)), "the running copy was not handed the files");
        Assert.Equal(["C:\\Books\\Ünïcödé 書\\01 \"a\".mp3", @"C:\Books\Dune"], paths);
        releaseFirst.Set(); releaseSecond.Set();
    }

    // A plain second launch, as from the Start menu, hands over no files: the running copy shows its window.
    [Fact]
    public async Task ALaunchWithNoFilesAsksTheRunningCopyToShowItself()
    {
        var handed = new BlockingCollection<string[]>();
        var (first, releaseFirst) = Hold(_data, TimeSpan.Zero, open: p => { handed.Add(p); return true; });
        Assert.NotNull(await first);

        var (second, releaseSecond) = Hold(_data, TimeSpan.FromSeconds(30));

        Assert.Null(await second);
        Assert.True(handed.TryTake(out var paths, TimeSpan.FromSeconds(10)), "the running copy was not asked to show its window");
        Assert.Empty(paths);
        releaseFirst.Set(); releaseSecond.Set();
    }

    // Explorer starts one copy per selected file, all at once, and the first may still be starting.
    [Fact]
    public async Task LaunchesAtOnceWhileTheFirstStartsEachHandOverTheirFiles()
    {
        var handed = new ConcurrentBag<string>();
        var (first, releaseFirst) = Hold(_data, TimeSpan.Zero, open: p => { foreach (var x in p) handed.Add(x); return true; }, listenAfter: TimeSpan.FromSeconds(1));
        Assert.NotNull(await first);

        var launches = Enumerable.Range(0, 4).Select(i => Hold(_data, TimeSpan.FromSeconds(30), [$@"C:\Books\{i}.mp3"])).ToList();

        foreach (var (claimed, _) in launches) Assert.Null(await claimed);
        Assert.Equal(["C:\\Books\\0.mp3", "C:\\Books\\1.mp3", "C:\\Books\\2.mp3", "C:\\Books\\3.mp3"], handed.Order());
        releaseFirst.Set(); launches.ForEach(l => l.Release.Set());
    }

    // A launch the running copy fails to open, from a bug say, is written to the error log, and the next is handed over.
    [Fact]
    public async Task AnOpenThatFailsIsLoggedAndLaterLaunchesAreStillHandedOver()
    {
        var handed = new BlockingCollection<string[]>();
        var (first, releaseFirst) = Hold(_data, TimeSpan.Zero, open: p => p is ["bad"] ? throw new InvalidCastException("open failed") : handed.TryAdd(p));
        Assert.NotNull(await first);

        var (bad, releaseBad) = Hold(_data, TimeSpan.FromSeconds(2), ["bad"]);
        await bad; releaseBad.Set();
        var (good, releaseGood) = Hold(_data, TimeSpan.FromSeconds(30), [@"C:\Books\Dune"]);

        Assert.Null(await good);
        Assert.True(handed.TryTake(out var paths, TimeSpan.FromSeconds(10)), "the running copy stopped listening");
        Assert.Equal([@"C:\Books\Dune"], paths);
        Assert.Contains("open failed", File.ReadAllText(Path.Combine(_data, "errors.log")));
        releaseFirst.Set(); releaseGood.Set();
        Directory.Delete(_data, true);
    }

    // Another program that holds the pipe's name while the running copy starts to listen delays it; it listens once the name is free.
    [Fact]
    public async Task TheRunningCopyListensOnceAPipeOfTheSameNameIsGone()
    {
        var squatter = new NamedPipeServerStream(SingleInstance.Name(_data)[@"Local\".Length..] + "-" + Process.GetCurrentProcess().SessionId, PipeDirection.InOut, 1);
        var handed = new BlockingCollection<string[]>();
        var (first, releaseFirst) = Hold(_data, TimeSpan.Zero, open: p => handed.TryAdd(p));
        Assert.NotNull(await first);
        await Task.Delay(500);
        squatter.Dispose();

        var (second, releaseSecond) = Hold(_data, TimeSpan.FromSeconds(30), [@"C:\Books\Dune"]);

        Assert.Null(await second);
        Assert.True(handed.TryTake(out _, TimeSpan.FromSeconds(10)), "the running copy never listened");
        releaseFirst.Set(); releaseSecond.Set();
    }

    // A running copy that takes the files and never answers, hung say, holds a launch up for 15 s and no longer. The launch
    // then ends rather than send them again, as the running copy may yet open them.
    [Fact]
    public async Task ALaunchStopsWaitingForARunningCopyThatNeverAnswers()
    {
        var (first, releaseFirst) = Hold(_data, TimeSpan.Zero);
        Assert.NotNull(await first);
        using var hung = new NamedPipeServerStream(SingleInstance.Name(_data)[@"Local\".Length..] + "-" + Process.GetCurrentProcess().SessionId, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var connected = hung.WaitForConnectionAsync();
        var time = Stopwatch.StartNew();

        var (second, releaseSecond) = Hold(_data, TimeSpan.FromSeconds(2), [@"C:\Books\Dune"]);

        Assert.Null(await second.WaitAsync(TimeSpan.FromSeconds(40)));
        Assert.InRange(time.Elapsed, TimeSpan.FromSeconds(14), TimeSpan.FromSeconds(30));
        await connected;
        releaseFirst.Set(); releaseSecond.Set();
    }

    // The pipe is this user's own, as a copy run as administrator is this user too: one started from Run as administrator
    // or an elevated file manager hands over as any other. No other user may send files to it, and while the copy that
    // listens is elevated, no copy that is not may either.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePipeIsThisUsersOwnAndOpenToNoOtherUser(bool elevated)
    {
        var me = WindowsIdentity.GetCurrent().User!;

        var security = SingleInstance.Security(me, elevated);

        var only = elevated ? new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null) : me;
        Assert.Equal(only, security.GetOwner(typeof(SecurityIdentifier)));
        var rule = Assert.Single(security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<PipeAccessRule>());
        Assert.Equal((AccessControlType.Allow, only), (rule.AccessControlType, rule.IdentityReference));
    }

    // This test is not elevated, as no copy started from Explorer is. It may not make a pipe as an elevated copy's, so it
    // cannot take the files of a launch run as administrator; and a pipe open to the Administrators group alone refuses it
    // even where it is the owner.
    [Fact]
    public void ACopyThatIsNotElevatedCanNeitherPoseAsNorSendFilesToOneThatIs()
    {
        var name = "Audlet-test-" + Guid.NewGuid().ToString("N");
        var me = WindowsIdentity.GetCurrent().User!;
        // A build machine runs its tests as administrator, where both are allowed and there is nothing to show.
        if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) return;

        var posed =Assert.Throws<IOException>(() => NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, SingleInstance.Security(me, elevated: true)));
        Assert.Equal(unchecked((int)0x8007051B), posed.HResult);   // this security ID may not be assigned as the owner

        var adminsOnly = SingleInstance.Security(me, elevated: true);
        adminsOnly.SetOwner(me);
        using var server = NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, adminsOnly);
        using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut);
        Assert.Throws<UnauthorizedAccessException>(() => client.Connect(1000));
    }

    // A copy run as administrator holds the claim, which a copy that is not may not open: the launch learns that at once,
    // as an error the app tells the listener of, and does not wait or crash.
    [Fact]
    public void AClaimThisCopyMayNotOpenIsRefusedAtOnce()
    {
        var onlySystem = new MutexSecurity();
        onlySystem.AddAccessRule(new MutexAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), MutexRights.FullControl, AccessControlType.Allow));
        using var elevated = MutexAcl.Create(false, SingleInstance.Name(_data), out _, onlySystem);
        var time = Stopwatch.StartNew();

        Assert.Throws<UnauthorizedAccessException>(() => SingleInstance.Claim(_data, TimeSpan.FromSeconds(10), [@"C:\Books\Dune"]));
        Assert.True(time.Elapsed < TimeSpan.FromSeconds(2), $"the launch waited {time.Elapsed}");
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

    // Restore starts a new copy and then quits. The quitting copy takes nothing, and the new copy waits for it to let go
    // and carries on in its place.
    [Fact]
    public async Task ALaunchWhileTheRunningCopyIsQuittingCarriesOnOnceItHasQuit()
    {
        ManualResetEventSlim? releaseFirst = null;
        var (first, release) = Hold(_data, TimeSpan.Zero, open: _ => { releaseFirst!.Set(); return false; });
        releaseFirst = release;
        Assert.NotNull(await first);

        var (second, releaseSecond) = Hold(_data, TimeSpan.FromSeconds(30), [@"C:\Books\Dune"]);

        Assert.NotNull(await second);
        releaseSecond.Set();
    }
}
