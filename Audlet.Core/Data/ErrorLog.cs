namespace Audlet.Data;

// Unhandled exceptions land in errors.log next to the data files, so a crash can be read back later.
public static class ErrorLog
{
    public const int MaxBytes = 512 * 1024;

    public static string FilePath(string root) => Path.Combine(root, "errors.log");

    // After an error nothing else caught: the details first, then the library as it stands (save is null until the library
    // has loaded). Returns what the listener is told. seen holds this run's errors: only the first saves, and each is written
    // once, so one that repeats on every tick of a timer neither saves many times a second nor pushes the first out of the log.
    public static string WriteAndSave(string root, string where, Exception ex, Action? save, HashSet<string> seen)
    {
        bool first, fresh;
        lock (seen) { first = seen.Count == 0; fresh = seen.Add(ex.ToString()); }
        if (fresh) Write(root, where, ex);
        var saved = false;
        if (save is not null && first)
            try { save(); saved = true; }
            catch (Exception failed) { Write(root, "save", failed); }
        return "Something went wrong, and Audlet " + (saved ? "has saved" : "could not save") + " your library. The details are in " + FilePath(root) + ".";
    }

    public static void Write(string root, string where, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(root);
            var path = FilePath(root);
            // Keep the file bounded: once it grows past the cap, drop the older half.
            if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
            {
                var text = File.ReadAllText(path);
                File.WriteAllText(path, text[(text.Length / 2)..]);
            }
            var nl = Environment.NewLine;
            File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + " [" + where + "] Audlet " + UpdateChecker.Current + nl + ex + nl + nl);
        }
        catch (Exception) { }
    }
}
