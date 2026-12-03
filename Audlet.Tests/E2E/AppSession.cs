using System.Diagnostics;
using System.Text.Json;
using System.Windows.Automation;
using System.Windows.Input;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Audlet.Tests.E2E;

// Launches the real executable against a throwaway data folder and a generated library of tone files.
public sealed class AppSession : IDisposable
{
    public string DataDir { get; }
    public string LibraryDir { get; }
    public string DuneId => Path.Combine(LibraryDir, "Frank Herbert", "Dune");
    private Process? _process;
    private AutomationElement? _root;

    public AppSession()
    {
        var stamp = Guid.NewGuid().ToString("N");
        DataDir = Path.Combine(Path.GetTempPath(), "wap-e2e-" + stamp, "data");
        LibraryDir = Path.Combine(Path.GetTempPath(), "wap-e2e-" + stamp, "library");
        Directory.CreateDirectory(DataDir);
        Tone(Path.Combine(LibraryDir, "Andy Weir", "Project Hail Mary", "01 - Part One.wav"), 20, 440);
        Tone(Path.Combine(LibraryDir, "Andy Weir", "Project Hail Mary", "02 - Part Two.wav"), 20, 660);
        Tone(Path.Combine(LibraryDir, "Frank Herbert", "Dune", "CD1", "01.wav"), 15, 330);
        Tone(Path.Combine(LibraryDir, "Frank Herbert", "Dune", "CD2", "01.wav"), 15, 550);
        Tone(Path.Combine(LibraryDir, "Piranesi.wav"), 12, 500);
    }

    public void WriteSettings(object settings) =>
        File.WriteAllText(Path.Combine(DataDir, "settings.json"), JsonSerializer.Serialize(settings));

    public AutomationElement Launch()
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "Audlet.exe");
        // Redirecting output detaches the app from the test host console, so the runner never waits on it.
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        psi.Environment["AUDLET_DATA_DIR"] = DataDir;
        _process = Process.Start(psi)!;
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            _process.Refresh();
            if (_process.HasExited) throw new InvalidOperationException("The app exited during startup with code " + _process.ExitCode);
            if (_process.MainWindowHandle != IntPtr.Zero)
            {
                _root = AutomationElement.FromHandle(_process.MainWindowHandle);
                return _root;
            }
            Thread.Sleep(200);
        }
        throw new TimeoutException("The main window did not appear.");
    }

    public AutomationElement Root => _root ?? throw new InvalidOperationException("Launch first.");
    public Process Process => _process ?? throw new InvalidOperationException("Launch first.");

    public AutomationElement WaitFor(string automationId, int timeoutMs = 15000)
    {
        var cond = new PropertyCondition(AutomationElement.AutomationIdProperty, automationId);
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            var el = Root.FindFirst(TreeScope.Descendants, cond);
            if (el is not null) return el;
            Thread.Sleep(200);
        }
        throw new TimeoutException("No element with automation id " + automationId);
    }

    public AutomationElement WaitForName(string name, int timeoutMs = 15000)
    {
        var cond = new PropertyCondition(AutomationElement.NameProperty, name);
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            var el = Root.FindFirst(TreeScope.Descendants, cond);
            if (el is not null) return el;
            Thread.Sleep(200);
        }
        throw new TimeoutException("No element named " + name);
    }

    public string Text(string automationId)
    {
        try { return WaitFor(automationId).Current.Name; }
        catch (System.Runtime.InteropServices.COMException) { return ""; }
        catch (ElementNotAvailableException) { return ""; }
    }

    public AutomationElement WaitForButton(string name, int timeoutMs = 15000)
    {
        var cond = new AndCondition(new PropertyCondition(AutomationElement.NameProperty, name),
                                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
        // Popups are separate top-level windows, so look through every window the app owns.
        var windows = new PropertyCondition(AutomationElement.ProcessIdProperty, _process!.Id);
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            foreach (AutomationElement w in AutomationElement.RootElement.FindAll(TreeScope.Children, windows))
            {
                var el = w.FindFirst(TreeScope.Descendants, cond);
                if (el is not null) return el;
            }
            Thread.Sleep(200);
        }
        throw new TimeoutException("No button named " + name);
    }

    public void InvokeButton(string name) =>
        ((InvokePattern)WaitForButton(name).GetCurrentPattern(InvokePattern.Pattern)).Invoke();

    public string WaitForText(string automationId, Func<string, bool> ready, int timeoutMs = 15000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        var last = "";
        while (DateTime.UtcNow < deadline)
        {
            last = Text(automationId);
            if (ready(last)) return last;
            Thread.Sleep(200);
        }
        throw new TimeoutException("Text of " + automationId + " stayed at " + last);
    }

    public void Invoke(string automationId) =>
        ((InvokePattern)WaitFor(automationId).GetCurrentPattern(InvokePattern.Pattern)).Invoke();

    public void SelectNav(string label) =>
        ((SelectionItemPattern)WaitForName(label).GetCurrentPattern(SelectionItemPattern.Pattern)).Select();

    public int CountByAutomationId(string automationId) =>
        Root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, automationId)).Count;

    public void CloseAndWait()
    {
        if (_process is null || _process.HasExited) return;
        try { ((WindowPattern)Root.GetCurrentPattern(WindowPattern.Pattern)).Close(); }
        catch (Exception) { _process.CloseMainWindow(); }
        if (!_process.WaitForExit(15000)) throw new TimeoutException("The app did not exit after Close.");
    }

    // Keyboard tests press real keys, and only while this app owns the foreground: one that cannot have it fails rather
    // than type into another program. A locked workstation gives no window the foreground, so they fail there.
    public void Activate()
    {
        if (OwnsForeground()) return;
        var r = Root.Current.BoundingRectangle;
        ClickAt((int)(r.Left + r.Width / 2), (int)(r.Top + 20));   // the window's own title strip
        for (var i = 0; i < 20 && !OwnsForeground(); i++) Thread.Sleep(100);
        if (!OwnsForeground()) throw new InvalidOperationException("This app did not take the foreground; no key will be sent.");
    }

    // A real left click in the middle of an element of this app, which must own the foreground.
    public void Click(AutomationElement target)
    {
        if (!OwnsForeground()) throw new InvalidOperationException("This app does not own the foreground; no click sent.");
        var r = target.Current.BoundingRectangle;
        ClickAt((int)(r.Left + r.Width / 2), (int)(r.Top + r.Height / 2));
        Thread.Sleep(500);
    }

    // Clicks only after checking that the window under the point is this app's.
    private void ClickAt(int x, int y)
    {
        GetWindowThreadProcessId(GetAncestor(WindowFromPoint(new Point { X = x, Y = y }), 2), out var owner);
        if (owner != Process.Id) throw new InvalidOperationException("Another window is under the point; no click sent.");
        SetCursorPos(x, y);
        mouse_event(2, 0, 0, 0, 0); mouse_event(4, 0, 0, 0, 0);
    }

    // Sends the key and returns at once: the test then waits for what the key should change.
    public void Press(Key key, ModifierKeys mods = ModifierKeys.None)
    {
        if (!OwnsForeground()) throw new InvalidOperationException($"This app does not own the foreground; {key} not sent.");
        var held = new[] { (ModifierKeys.Control, Key.LeftCtrl), (ModifierKeys.Shift, Key.LeftShift) }
            .Where(m => mods.HasFlag(m.Item1)).Select(m => m.Item2).ToList();
        foreach (var m in held) Send(m, up: false);
        Send(key, up: false); Send(key, up: true);
        foreach (var m in Enumerable.Reverse(held)) Send(m, up: true);
    }

    // What has keyboard focus, as a screen reader is told.
    public AutomationElement Focused() => AutomationElement.FocusedElement;

    // Presses a key that moves keyboard focus, waits until focus has left the element it was on, and returns where it went.
    public AutomationElement Move(Key key, ModifierKeys mods = ModifierKeys.None)
    {
        var from = Focused();
        var name = from.Current.Name;
        Press(key, mods);
        WaitUntil(() => !Automation.Compare(Focused(), from), $"{key} moving focus off '{name}'");
        return Focused();
    }

    // Presses Tab until the focused element has this automation id or name.
    public AutomationElement TabTo(string idOrName, int most = 40)
    {
        for (var i = 0; i < most; i++)
        {
            var f = Move(Key.Tab).Current;
            if (f.AutomationId == idOrName || f.Name == idOrName) return Focused();
        }
        throw new TimeoutException("Tab never reached " + idOrName);
    }

    // Waits until keyboard focus is on the element with this automation id or name, as a key press should leave it.
    public AutomationElement WaitForFocus(string idOrName)
    {
        try { WaitUntil(() => Focused().Current is var f && (f.AutomationId == idOrName || f.Name == idOrName), "focus on " + idOrName); }
        catch (TimeoutException e) { throw new TimeoutException($"{e.Message}; it is on '{Focused().Current.Name}'"); }
        return Focused();
    }

    // Holds a key down: the press, then what it should bring about, waited for with the key still down, then key-downs
    // with no key-up between, as auto-repeat sends them, then the key-up, which also goes only to this app.
    public void Hold(Key key, Action whileDown, int repeats = 3)
    {
        if (!OwnsForeground()) throw new InvalidOperationException($"This app does not own the foreground; {key} not sent.");
        Send(key, up: false);
        try
        {
            whileDown();
            for (var i = 0; i < repeats; i++)
            {
                Thread.Sleep(50);   // about the pace of auto-repeat
                if (!OwnsForeground()) throw new InvalidOperationException($"This app lost the foreground; {key} not repeated.");
                Send(key, up: false);
            }
        }
        finally
        {
            Activate();
            Send(key, up: true);
        }
    }

    // Checks that what a key press must not change stays as it is for a while.
    public static void Holds(Func<bool> state, string what, int ms = 1000)
    {
        var end = DateTime.UtcNow.AddMilliseconds(ms);
        for (; DateTime.UtcNow < end; Thread.Sleep(50)) Assert.True(state(), "Changed: " + what);
    }

    // Polls until what a key press should change has changed; throws, naming the change, when it never comes.
    public static void WaitUntil(Func<bool> done, string change, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!Done())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Never happened: " + change);
            Thread.Sleep(50);
        }
        bool Done() { try { return done(); } catch (ElementNotAvailableException) { return false; } }
    }

    // Brings the window back from the tray as a click on its icon does, through UI Automation alone: the shell's button
    // for hidden icons, then the icon named after this app and the book this test plays. That button is looked for by its
    // English name, so a shell that shows neither it nor the icon skips the test instead of failing it.
    public void ShowFromTray(string book)
    {
        var windows = AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition).Cast<AutomationElement>();
        AutomationElement? Find(Func<string, bool> name) => windows.Where(w => w.Current.ClassName is "Shell_TrayWnd" or "TopLevelWindowForOverflowXamlIsland")
            .SelectMany(w => w.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)).Cast<AutomationElement>())
            .FirstOrDefault(b => name(b.Current.Name));
        var more = Find(n => n.StartsWith($"Audlet {book} - ")) is null ? Find(n => n == "Show Hidden Icons") : null;
        if (more is not null) ((InvokePattern)more.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        AutomationElement? icon = null;
        for (var i = 0; i < 20 && icon is null; i++) { windows = AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition).Cast<AutomationElement>(); icon = Find(n => n.StartsWith($"Audlet {book} - ")); if (icon is null) Thread.Sleep(200); }
        if (icon is null && more is null) throw new SkipException($"The taskbar shows neither the tray icon for {book} nor a button named \"Show Hidden Icons\", the English name this test looks for, so the window cannot be brought back from the tray here.");
        ((InvokePattern)(icon ?? throw new TimeoutException("No tray icon for " + book)).GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        for (var i = 0; i < 25 && !IsWindowVisible((IntPtr)Root.Current.NativeWindowHandle); i++) Thread.Sleep(200);
        if (!IsWindowVisible((IntPtr)Root.Current.NativeWindowHandle)) throw new TimeoutException("The window did not come back from the tray.");
    }

    // Where the open pop-up that holds the named control is on screen. A pop-up is a window of its own, which UI Automation
    // shows inside the main one; a tooltip is one too, so the pop-up is told apart by what it holds.
    public System.Windows.Rect WaitForPopup(string holding)
    {
        var named = new PropertyCondition(AutomationElement.NameProperty, holding);
        for (var i = 0; i < 25; i++)
        {
            var windows = new List<IntPtr>();
            EnumWindows((w, _) =>
            {
                GetWindowThreadProcessId(w, out var owner);
                if (owner == Process.Id && IsWindowVisible(w) && w != (IntPtr)Root.Current.NativeWindowHandle) windows.Add(w);
                return true;
            }, IntPtr.Zero);
            foreach (var w in windows)
                if (AutomationElement.FromHandle(w).FindFirst(TreeScope.Subtree, named) is not null && GetWindowRect(w, out var r))
                    return new System.Windows.Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
            Thread.Sleep(200);
        }
        throw new TimeoutException("No pop-up holding " + holding + " opened.");
    }

    private struct Box { public int Left, Top, Right, Bottom; }
    private delegate bool EnumProc(IntPtr window, IntPtr data);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc proc, IntPtr data);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Box box);

    private bool OwnsForeground() { GetWindowThreadProcessId(GetForegroundWindow(), out var owner); return owner == Process.Id; }

    private static void Send(Key key, bool up)
    {
        var vk = (byte)KeyInterop.VirtualKeyFromKey(key);
        var extended = key is Key.Left or Key.Right or Key.Up or Key.Down
            or Key.Home or Key.End or Key.PageUp or Key.PageDown
            or Key.Delete or Key.Apps;
        keybd_event(vk, 0, (extended ? 1u : 0) | (up ? 2u : 0), 0);
    }

    private struct Point { public int X, Y; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, nuint extra);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, nuint extra);

    public JsonDocument ReadLibrary() => JsonDocument.Parse(File.ReadAllText(Path.Combine(DataDir, "library.json")));

    public JsonElement ReadBook(string id) =>
        ReadLibrary().RootElement.GetProperty("books").EnumerateArray()
            .First(b => string.Equals(b.GetProperty("id").GetString(), id, StringComparison.OrdinalIgnoreCase));

    public void Dispose()
    {
        try { if (_process is { HasExited: false }) _process.Kill(); } catch (Exception) { }
        try { Directory.Delete(Path.GetDirectoryName(DataDir)!, true); } catch (Exception) { }
    }

    public static void WriteTone(string path, int seconds, double hz) => Tone(path, seconds, hz);

    private static void Tone(string path, int seconds, double hz)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        const int rate = 22050;
        var frames = rate * seconds;
        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);
        w.Write("RIFF"u8); w.Write(36 + frames * 4); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(rate); w.Write(rate * 4); w.Write((short)4); w.Write((short)16);
        w.Write("data"u8); w.Write(frames * 4);
        for (var i = 0; i < frames; i++)
        {
            var v = (short)(8000 * Math.Sin(2 * Math.PI * hz * i / rate));
            w.Write(v); w.Write(v);
        }
    }
}
