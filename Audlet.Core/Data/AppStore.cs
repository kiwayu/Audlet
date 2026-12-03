using System.Globalization;
using System.Text.Json;
using Audlet.Models;

namespace Audlet.Data;

public sealed class AppStore
{
    private readonly string _folder;
    private readonly object _gate = new();
    private CancellationTokenSource? _pending;
    private long _taken, _written;   // numbers each save in the order its state was read, and the newest one written

    public AppStore(string folder) => _folder = folder;

    public int DebounceMs { get; init; } = 2000;
    public LibraryFile Library { get; private set; } = new();
    public Settings Settings { get; private set; } = new();
    public StatsFile Stats { get; private set; } = new();
    public string? LoadNotice { get; private set; }   // what the listener is told when Load fell back to a copy

    public void Load()
    {
        Directory.CreateDirectory(_folder);
        LoadNotice = null;
        Library = Read<LibraryFile>("library.json");
        Settings = Read<Settings>("settings.json");
        Stats = Read<StatsFile>("stats.json");
        Stats.MoveBuddhistYears(DateTime.Today.Year);   // DateTime's year is Gregorian whatever the Windows calendar
    }

    public void SaveNow()
    {
        lock (_gate)
        {
            _pending?.Cancel();
            _pending = null;
            _written = Interlocked.Increment(ref _taken);
            WriteAll(Library, Settings, Stats);
        }
    }

    public Task SaveCopyAsync() => Task.Run(TakeCopy());

    // Copies on the calling thread, which owns the lists, and returns the write of that copy for a worker: copying takes
    // about a millisecond where writing takes tens, and a worker reading lists while they change writes a torn file.
    // A save that read newer state may run before the worker does (the exit save); the older copy is then dropped.
    private Action TakeCopy()
    {
        var library = new LibraryFile { Books = Library.Books.Select(b => b.Copy()).ToList() };
        var settings = Settings.Copy();
        var stats = Stats.Copy();
        var taken = Interlocked.Increment(ref _taken);
        return () =>
        {
            lock (_gate)
            {
                if (taken < _written) return;
                _written = taken;
                WriteAll(library, settings, stats);
            }
        };
    }

    private void WriteAll(LibraryFile library, Settings settings, StatsFile stats)
    {
        Directory.CreateDirectory(_folder);
        Write("library.json", library);
        Write("settings.json", settings);
        Write("stats.json", stats);
    }

    // The copy is taken now, on the calling thread; only its write waits out the debounce.
    public void SaveSoon()
    {
        var write = TakeCopy();
        lock (_gate)
        {
            _pending?.Cancel();
            var cts = _pending = new CancellationTokenSource();
            var token = cts.Token;
            Task.Delay(DebounceMs, token).ContinueWith(t =>
            {
                if (!t.IsCanceled) write();
            }, TaskScheduler.Default);
        }
    }

    private T Read<T>(string name) where T : class, new()
    {
        var path = Path.Combine(_folder, name);
        var (tmp, bak) = (path + ".tmp", path + ".bak");
        var missing = !File.Exists(path);
        if (missing && !File.Exists(bak) && !File.Exists(tmp)) return new T();   // the first run
        if (!missing && Parse<T>(path) is { } value) return value;
        // Damaged: empty, full of zeros after a power cut, or cut short. Or missing: a save stopped half way, after setting
        // the file aside as .bak and before putting the new one, written as .tmp, in its place. Fall back to that .tmp when it
        // is the newer, then to the copy the last save kept, then to the newest daily backup, and set a damaged file aside
        // under a name no earlier one has.
        var daily = Backup.DailyCopies(_folder).Select(d => Path.Combine(d.Folder, name)).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc);
        string[] copies = File.GetLastWriteTimeUtc(tmp) > File.GetLastWriteTimeUtc(bak) ? [tmp, bak] : [bak];
        var (restored, from) = copies.Concat(daily).Select(c => (Value: Parse<T>(c), From: c)).FirstOrDefault(c => c.Value is not null);
        var bad = path + ".bad";
        for (var n = 2; File.Exists(bad); n++) bad = path + ".bad" + n;
        if (!missing) File.Move(path, bad);
        if (restored is not null) File.Copy(from, path);   // so a crash before the next save still starts from the copy
        var what = name switch { "library.json" => "library", "settings.json" => "settings", _ => "statistics" };
        var was = "The " + what + " file was " + (missing ? "missing" : "damaged");
        var notice = restored is not null
            ? was + ". Audlet restored the copy from " + File.GetLastWriteTime(from).ToString("d MMMM", CultureInfo.InvariantCulture) + "."
            : was + " and no copy could be read, so Audlet started without it.";
        LoadNotice = LoadNotice is null ? notice : LoadNotice + " " + notice;
        return restored ?? new T();
    }

    private static T? Parse<T>(string path) where T : class
    {
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json.Options); }
        catch (JsonException) { return null; }
    }

    private void Write<T>(string name, T value)
    {
        var path = Path.Combine(_folder, name);
        var tmp = path + ".tmp";
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, Json.Options);
        // On the disk before it takes the file's place, so a power cut leaves the old file or the new one, never a hole.
        using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }
        // The file replaced stays as .bak, the first copy Load turns to when the file is damaged. When that fails (a .bak
        // held open by another program, or a swap stopped half way) the new file still takes its place; when that fails
        // too, the save throws and the next one tries again.
        try { if (File.Exists(path)) { File.Replace(tmp, path, path + ".bak"); return; } }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        File.Move(tmp, path, overwrite: true);
    }
}
