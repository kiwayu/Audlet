using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Audlet.Data;

namespace Audlet;

// One running copy per data folder, so two copies never save the library over each other. A second launch hands the
// files it was asked to open to the running copy, which shows its window and opens them, and exits. Copies with different
// data folders (AUDLET_DATA_DIR) run side by side.
public sealed class SingleInstance : IDisposable
{
    private const int MostBytes = 1 << 20;   // a command line holds at most 32767 characters
    private readonly Mutex _mutex;
    private readonly string _pipe;
    private readonly string _dataFolder;
    private readonly CancellationTokenSource _stop = new();
    private readonly HashSet<string> _errors = [];

    private SingleInstance(Mutex mutex, string pipe, string dataFolder) { _mutex = mutex; _pipe = pipe; _dataFolder = dataFolder; }

    public static string Name(string dataFolder) =>
        @"Local\Audlet-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            Path.GetFullPath(dataFolder).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant())))[..32];

    // Pipe names are not kept apart per Windows session as Local\ names are.
    private static string PipeName(string name) => name[@"Local\".Length..] + "-" + Process.GetCurrentProcess().SessionId;

    // This user, elevated or not. .NET's CurrentUserOnly goes by the token's default owner instead, which in a copy run as
    // administrator is the Administrators group, so such a copy could not hand files to one that is not.
    private static readonly SecurityIdentifier Me = WindowsIdentity.GetCurrent().User!;
    private static readonly SecurityIdentifier Admins = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly bool Elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    // The pipe is owned by, and open to, this user alone. An elevated copy's is the Administrators group's, which a copy
    // that is not elevated holds only to be refused by: it can neither send files to that pipe, nor, as its owner, change
    // who may, nor make a pipe of that owner to take an elevated launch's files.
    public static PipeSecurity Security(SecurityIdentifier user, bool elevated)
    {
        var only = elevated ? Admins : user;
        var security = new PipeSecurity();
        security.SetOwner(only);
        security.AddAccessRule(new PipeAccessRule(only, PipeAccessRights.FullControl, AccessControlType.Allow));
        return security;
    }

    // A pipe a copy of this user's listens on: one that is not elevated, or, for a launch that is, one that is.
    private static bool Ours(IdentityReference? owner) => owner == Me || Elevated && owner == Admins;

    // The claim on the data folder, or null once the running copy has taken the paths. A copy that is quitting, as when
    // Restore starts the app again, takes nothing and lets go within the wait, and this one then carries on in its place.
    // Throws UnauthorizedAccessException when a copy run as administrator holds the claim and this one is not elevated.
    public static SingleInstance? Claim(string dataFolder, TimeSpan wait, IReadOnlyList<string> paths)
    {
        var name = Name(dataFolder);
        var pipe = PipeName(name);
        var mutex = new Mutex(false, name);
        if (Acquire(mutex)) return new SingleInstance(mutex, pipe, dataFolder);
        AllowSetForegroundWindow(-1);   // this launch came from the user, so the running copy may come to the front
        var until = DateTime.UtcNow + wait;
        do
        {
            if (Handed(pipe, paths)) { mutex.Dispose(); return null; }
            Thread.Sleep(50);
            if (Acquire(mutex)) return new SingleInstance(mutex, pipe, dataFolder);
        } while (DateTime.UtcNow < until);
        mutex.Dispose();
        return null;
    }

    private static bool Acquire(Mutex mutex)
    {
        try { return mutex.WaitOne(0); }
        catch (AbandonedMutexException) { return true; }   // the last copy ended without letting go
    }

    // True once the running copy answers that it took the paths. It listens only once its window is up, so a launch
    // during its start keeps asking. One that has the paths and gives no answer in 15 s, hung or stuck, is left to them:
    // sent again, they could open twice.
    private static bool Handed(string pipe, IReadOnlyList<string> paths)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
            client.Connect(100);
            if (!Ours(client.GetAccessControl().GetOwner(typeof(SecurityIdentifier)))) return false;   // another user's pipe of this name is sent nothing
            return Send(client, Encoding.UTF8.GetBytes(string.Join('\n', paths))).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) { return true; }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { return false; }
    }

    // Each step goes on off the thread that waits for it, the UI thread of a launch that is starting, which it would block.
    private static async Task<bool> Send(NamedPipeClientStream client, byte[] body)
    {
        using var answer = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await client.WriteAsync(BitConverter.GetBytes(body.Length), answer.Token).ConfigureAwait(false);
        await client.WriteAsync(body, answer.Token).ConfigureAwait(false);
        var reply = new byte[1];
        return await client.ReadAsync(reply, answer.Token).ConfigureAwait(false) == 1 && reply[0] == 1;
    }

    // From now on, each launch's paths go to open on a pool thread, one launch at a time. Open says whether it took them.
    public void OnOpenRequested(Func<string[], bool> open) => _ = Task.Run(() => Listen(open));

    private async Task Listen(Func<string[], bool> open)
    {
        while (true)
        {
            try
            {
                // Throws while another program holds the name.
                await using var server = NamedPipeServerStreamAcl.Create(_pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0,
                    Security(Me, Elevated));
                try { await server.WaitForConnectionAsync(_stop.Token); }
                catch (OperationCanceledException) { return; }
                try
                {
                    using var slow = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                    slow.CancelAfter(TimeSpan.FromSeconds(5));   // a launch that connects and says nothing does not hold up the next
                    var length = new byte[4];
                    await server.ReadExactlyAsync(length, slow.Token);
                    var body = new byte[Math.Clamp(BitConverter.ToInt32(length), 0, MostBytes)];
                    await server.ReadExactlyAsync(body, slow.Token);
                    if (open(Encoding.UTF8.GetString(body).Split('\n', StringSplitOptions.RemoveEmptyEntries)))
                        await server.WriteAsync(new byte[] { 1 }, _stop.Token);
                }
                catch (OperationCanceledException) { }
                catch (IOException) { }   // the launch gave up or ended halfway
            }
            catch (Exception e)
            {
                // Nothing ends the listening while the app runs, or every later launch would wait out its claim and open
                // nothing: the error is logged once and the pipe made again after a pause.
                ErrorLog.WriteAndSave(_dataFolder, "listen", e, null, _errors);
                try { await Task.Delay(TimeSpan.FromSeconds(1), _stop.Token); }
                catch (OperationCanceledException) { return; }
            }
        }
    }

    // Called on the thread that claimed, which owns the mutex.
    public void Dispose()
    {
        _stop.Cancel();
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);
}
