using System.Text.Json.Nodes;
using Audlet.Data;
using Audlet.Library;
using Audlet.Player;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// The registry as a test keeps it: in memory, so no test reads or writes the real one.
internal sealed class FakeRegistry : IUserRegistry
{
    public Dictionary<(string Key, string Name), object> Values { get; } = [];
    public object? Get(string key, string name) => Values.GetValueOrDefault((key, name));
    public void Set(string key, string name, string value) => Values[(key, name)] = value;
    public void Delete(string key, string name) => Values.Remove((key, name));
}

// Start with Windows is the Run entry Windows starts at sign-in, as Windows has it: Task Manager and Settings > Apps >
// Startup turn an entry off in StartupApproved\Run without removing it, and the check box shows that too.
public class StartWithWindowsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-startup-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private MainViewModel Main()
    {
        var store = new AppStore(_dir) { DebounceMs = Timeout.Infinite };
        store.Load();
        return new MainViewModel(store, new PlaybackController(new FakePlayer(), store, UiTimer.Every), new CoverCache(Path.Combine(_dir, "covers"), new WpfCoverCodec()), new FakeShell())
            { StartWithWindows = Entry() };
    }

    private const string Exe = @"C:\Users\Ann\AppData\Local\Programs\Audlet\Audlet.exe";
    private const string Command = "\"" + Exe + "\" --startup";
    private readonly FakeRegistry _registry = new();
    private StartWithWindows Entry(string exe = Exe) => new(_registry, "Audlet", exe);
    private object? Run => _registry.Get(StartWithWindows.RunKey, "Audlet");

    [Fact]
    public void OffUntilTickedThenWindowsStartsThisCopyAtSignIn()
    {
        Assert.False(Entry().IsOn);

        Entry().IsOn = true;

        Assert.Equal(Command, Run);
        Assert.True(Entry().IsOn);
        Assert.True(Entry().StartsThis);
    }

    [Fact]
    public void UntickedItLeavesNothingBehind()
    {
        Entry().IsOn = true;
        _registry.Values[(StartWithWindows.ApprovedKey, "Audlet")] = new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };   // as Windows leaves one after a trip through Task Manager

        Entry().IsOn = false;

        Assert.Empty(_registry.Values);
        Assert.False(Entry().IsOn);
    }

    // The first byte is odd while Windows has the entry off: 03 from Task Manager, 01 as Settings > Apps > Startup left
    // them on this PC. 02 is on again, and an entry Windows never touched has no value there.
    [Theory]
    [InlineData(new byte[] { 3, 0, 0, 0, 0x37, 0x09, 0x06, 0xBC, 0x80, 0x02, 0xDD, 0x01 }, false)]
    [InlineData(new byte[] { 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, true)]
    [InlineData(new byte[] { 6, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, true)]
    [InlineData(new byte[0], true)]
    [InlineData(null, true)]
    public void TheCheckBoxShowsOffWhileWindowsHasTheEntryOff(byte[]? approved, bool on)
    {
        Entry().IsOn = true;
        if (approved is not null) _registry.Values[(StartWithWindows.ApprovedKey, "Audlet")] = approved;

        Assert.Equal(on, Entry().IsOn);
    }

    // Ticking the box is the listener's own choice, made after the one in Windows, so it turns the entry on again there too.
    [Fact]
    public void TickingItAfterWindowsTurnedItOffTurnsItOnInWindowsToo()
    {
        Entry().IsOn = true;
        _registry.Values[(StartWithWindows.ApprovedKey, "Audlet")] = new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };

        Entry().IsOn = true;

        Assert.True(Entry().IsOn);
        Assert.Null(_registry.Get(StartWithWindows.ApprovedKey, "Audlet"));
    }

    // Only the Run key says whether Audlet starts with Windows, so a settings file restored from a backup cannot disagree.
    // A copy moved elsewhere points the entry at itself when it starts, as the exe the entry named is gone, and leaves it
    // off if Windows has it off.
    [Fact]
    public void ACopyThatMovedPointsTheEntryAtItselfAndKeepsItOffIfWindowsHasItOff()
    {
        Entry(@"D:\Old place\Audlet.exe").IsOn = true;
        _registry.Values[(StartWithWindows.ApprovedKey, "Audlet")] = new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };

        Entry().Heal();

        Assert.Equal(Command, Run);
        Assert.False(Entry().IsOn);
        Assert.True(Entry().StartsThis);
    }

    // An installed copy beside an unzipped one: the entry stays with the copy it starts for as long as that copy is there,
    // so deleting either never leaves it naming a missing exe, and a copy run from any folder does not make itself the
    // command Windows runs at sign-in. The box shows it on, as Windows still starts Audlet with this library.
    [Fact]
    public void AnotherCopyThatIsStillThereKeepsTheEntry()
    {
        Directory.CreateDirectory(_dir);
        var installed = Path.Combine(_dir, "Audlet.exe");
        File.WriteAllText(installed, "");
        Entry(installed).IsOn = true;

        Entry().Heal();

        Assert.Equal("\"" + installed + "\" --startup", Run);
        Assert.True(Entry().IsOn);
        Assert.False(Entry().StartsThis);
    }

    // An entry Windows would run nothing from, as one written by hand or damaged, is taken over too.
    [Theory]
    [InlineData("")]
    [InlineData("\"")]
    [InlineData("D:\\Old\\Audlet.exe --startup")]
    public void AnEntryThatStartsNoExeThatIsThereIsTakenOver(string command)
    {
        _registry.Set(StartWithWindows.RunKey, "Audlet", command);

        Entry().Heal();

        Assert.Equal(Command, Run);
    }

    [Fact]
    public void ACopyThatIsNotSetToStartWritesNothing()
    {
        Entry().Heal();

        Assert.Empty(_registry.Values);
    }

    // Windows runs whatever command an entry holds. A start-up launch goes on only when its own data folder's entry starts
    // this very exe, so a test copy's entry or one left behind by another copy cannot start Audlet against the real library.
    [Theory]
    [InlineData(null, false)]
    [InlineData("\"D:\\Other\\Audlet.exe\" --startup", false)]
    [InlineData("\"" + Exe + "\"", false)]
    [InlineData("\"C:\\USERS\\ANN\\APPDATA\\LOCAL\\PROGRAMS\\AUDLET\\AUDLET.EXE\" --startup", true)]
    [InlineData(Command, true)]
    public void AStartUpLaunchIsThisCopysOnlyWhenItsEntryStartsThisExe(string? command, bool ours)
    {
        if (command is not null) _registry.Set(StartWithWindows.RunKey, "Audlet", command);

        Assert.Equal(ours, Entry().StartsThis);
    }

    // The box in Settings is the entry itself: nothing of it goes into settings.json, so a settings file from before, or
    // one restored from a backup, loads as it is and cannot say otherwise.
    [Fact]
    public void TheSettingsBoxReadsAndWritesTheEntryAndNothingInSettings()
    {
        var main = Main();
        var settings = new SettingsViewModel(main);
        Assert.False(settings.StartWithWindows);

        settings.StartWithWindows = true;
        main.Store.SaveNow();

        Assert.Equal(Command, Run);
        Assert.True(new SettingsViewModel(main).StartWithWindows);
        var saved = JsonNode.Parse(File.ReadAllText(Path.Combine(_dir, "settings.json")))!.AsObject();
        Assert.DoesNotContain(saved, p => p.Key.Contains("Startup", StringComparison.OrdinalIgnoreCase) || p.Key.Contains("Windows", StringComparison.OrdinalIgnoreCase));

        _registry.Values[(StartWithWindows.ApprovedKey, "Audlet")] = new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };   // then turned off in Task Manager
        Assert.False(new SettingsViewModel(main).StartWithWindows);
    }

    // At sign-in while Audlet already runs, the start-up launch hands over and nothing shows, opens or plays.
    [Fact]
    public void AStartUpLaunchHandedToTheRunningCopyDoesNothing()
    {
        var main = Main();
        Assert.False(main.Take(OpenedPaths.Parse(["--startup"], _dir)));
        Assert.Null(main.Toast);
        Assert.True(main.Take(OpenedPaths.Parse([], _dir)));   // a plain second launch still brings the window up
    }

    // A copy run with a data folder of its own (AUDLET_DATA_DIR) has an entry of its own, so it never touches the real one.
    [Fact]
    public void EachDataFolderHasAnEntryOfItsOwn()
    {
        Assert.Equal("Audlet", StartWithWindows.NameFor(null));
        Assert.Equal("Audlet", StartWithWindows.NameFor(""));
        Assert.Equal(@"Audlet (C:\Temp\trial data)", StartWithWindows.NameFor(@"C:\Temp\trial data"));
    }
}
