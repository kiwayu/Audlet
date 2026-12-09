namespace Audlet.Data;

// The current user's registry as Audlet uses it. The app's is the real one; a test keeps values in memory.
public interface IUserRegistry
{
    object? Get(string key, string name);   // a string or byte[] value, or null when there is none or it cannot be read
    void Set(string key, string name, string value);
    void Delete(string key, string name);   // nothing happens when the value is not there
}

// Audlet's entry in the current user's Run key, which Windows starts at sign-in. Task Manager and Settings > Apps > Startup
// turn an entry off without removing it: they keep a binary value of the same name under StartupApproved\Run, whose first
// byte is odd while the entry is off. The entry is the only record of the setting, so nothing else can disagree with it.
public sealed class StartWithWindows(IUserRegistry registry, string name, string exe)
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    // Each data folder has its own entry, so a copy run with AUDLET_DATA_DIR never changes the real one.
    public static string NameFor(string? dataDir) => dataDir is { Length: > 0 } ? "Audlet (" + dataDir + ")" : "Audlet";

    private string Command => "\"" + exe + "\" " + Library.OpenedPaths.StartupSwitch;

    // On when Windows will start Audlet at sign-in. Ticking the box after Windows turned the entry off is the listener's
    // later choice, so it turns the entry on in Windows too; unticking leaves no value behind in either key.
    public bool IsOn
    {
        get => registry.Get(RunKey, name) is string && !(registry.Get(ApprovedKey, name) is byte[] { Length: > 0 } approved && (approved[0] & 1) == 1);
        set
        {
            if (value) registry.Set(RunKey, name, Command); else registry.Delete(RunKey, name);
            registry.Delete(ApprovedKey, name);
        }
    }

    // A copy installed or moved elsewhere points the entry at itself as it starts, once the exe the entry starts is gone. One
    // that is still there keeps it, so an installed copy and an unzipped one never take it from each other, and deleting
    // either never leaves it naming a missing exe. Whether Windows has it off stays as it was.
    public void Heal()
    {
        if (registry.Get(RunKey, name) is string command && !command.Equals(Command, StringComparison.OrdinalIgnoreCase) && !File.Exists(ExeOf(command)))
            registry.Set(RunKey, name, Command);
    }

    // The exe a command starts: the quoted text at its start, or its first word.
    private static string ExeOf(string command) => command.StartsWith('"') ? command[1..].Split('"')[0] : command.Split(' ')[0];

    // Whether the entry starts this very exe, which a start-up launch checks before it does anything.
    public bool StartsThis => registry.Get(RunKey, name) is string command && command.Equals(Command, StringComparison.OrdinalIgnoreCase);
}
