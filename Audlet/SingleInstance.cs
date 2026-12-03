using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Audlet;

// One running copy per data folder, so two copies never save the library over each other. A second launch asks the
// running copy to show its window and exits. Copies with different data folders (AUDLET_DATA_DIR) run side by side.
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _show;
    private RegisteredWaitHandle? _waiting;

    private SingleInstance(Mutex mutex, EventWaitHandle show) { _mutex = mutex; _show = show; }

    public static string Name(string dataFolder) =>
        @"Local\Audlet-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            Path.GetFullPath(dataFolder).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant())))[..32];

    // The claim on the data folder, or null once the running copy has been asked to show itself. A copy that is quitting,
    // as when Restore starts the app again, lets go within the wait, and this one then carries on in its place.
    public static SingleInstance? Claim(string dataFolder, TimeSpan wait)
    {
        var name = Name(dataFolder);
        var mutex = new Mutex(false, name);
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, name + "-show");
        if (Acquire(mutex, TimeSpan.Zero)) return new SingleInstance(mutex, show);
        AllowSetForegroundWindow(-1);   // this launch came from the user, so the running copy may come to the front
        show.Set();
        if (Acquire(mutex, wait)) { show.Reset(); return new SingleInstance(mutex, show); }
        mutex.Dispose(); show.Dispose();
        return null;
    }

    private static bool Acquire(Mutex mutex, TimeSpan wait)
    {
        try { return mutex.WaitOne(wait); }
        catch (AbandonedMutexException) { return true; }   // the last copy ended without letting go
    }

    // Runs on a pool thread each time another launch asks.
    public void OnShowRequested(Action show) =>
        _waiting = ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => show(), null, Timeout.Infinite, executeOnlyOnce: false);

    // Called on the thread that claimed, which owns the mutex.
    public void Dispose()
    {
        _waiting?.Unregister(null);
        _mutex.ReleaseMutex();
        _mutex.Dispose(); _show.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);
}
