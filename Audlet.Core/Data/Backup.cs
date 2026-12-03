using System.Globalization;
using System.IO.Compression;

namespace Audlet.Data;

// Copies of the data files: a zip the user chooses, and a rolling daily copy kept beside the data.
public static class Backup
{
    public static readonly string[] Files = ["library.json", "settings.json", "stats.json"];
    public const int KeepDays = 7;

    public static string DailyFolder(string root) => Path.Combine(root, "backups");

    // Dates in file and folder names are Gregorian whatever the system calendar, so they sort and read the same everywhere.
    private static string Name(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static DateTime? Day(string name) =>
        DateTime.TryParseExact(name, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    // The daily copies, each in a folder named by its date. The copies Restore keeps are not among them.
    public static IEnumerable<(string Folder, DateTime Day)> DailyCopies(string root) =>
        Directory.Exists(DailyFolder(root))
            ? Directory.GetDirectories(DailyFolder(root)).Select(d => (Folder: d, Day: Day(Path.GetFileName(d))))
                .Where(d => d.Day is not null).Select(d => (d.Folder, d.Day!.Value))
            : [];

    // All but the newest KeepDays. A name dated after today was written by 1.2.0 under a Buddhist-era calendar (2569 for
    // 2026); it is left alone rather than taken for the newest.
    private static List<string> Pruned(IEnumerable<(string Item, DateTime Day)> copies, DateTime today) =>
        copies.Where(c => c.Day <= today).OrderByDescending(c => c.Day).Skip(KeepDays).Select(c => c.Item).ToList();

    public static void Create(string root, string zipPath)
    {
        if (File.Exists(zipPath)) File.Delete(zipPath);
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (var name in Files)
        {
            var path = Path.Combine(root, name);
            if (File.Exists(path)) zip.CreateEntryFromFile(path, name);
        }
        var covers = Path.Combine(root, "covers");
        if (Directory.Exists(covers))
            foreach (var cover in Directory.GetFiles(covers, "*.jpg"))
                zip.CreateEntryFromFile(cover, "covers/" + Path.GetFileName(cover));
    }

    // Writes a backup made by Create over the data folder. Only the known file names are accepted,
    // so an entry cannot name a path outside the folder.
    public static void Restore(string root, string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        if (!zip.Entries.Any(e => e.FullName == "library.json")) throw new InvalidDataException("That file is not an Audlet backup.");
        // Keep what is about to be replaced, so a wrong zip can be undone from the backups folder.
        var keep = Path.Combine(DailyFolder(root), Name(DateTime.Now) + "-before-restore-" + DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(keep);
        foreach (var name in Files)
            if (File.Exists(Path.Combine(root, name))) File.Copy(Path.Combine(root, name), Path.Combine(keep, name), overwrite: true);
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            var isData = Files.Contains(name);
            var isCover = name.StartsWith("covers/") && name.Count(c => c == '/') == 1 && name.EndsWith(".jpg") && !name.Contains("..");
            if (!isData && !isCover) continue;
            var target = Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
        }
    }

    // Keeps one copy of the data files per day and prunes the folder to the last KeepDays days.
    // With a second folder set, a zip of the whole data set is kept there as well, pruned the same way.
    public static void Daily(string root, DateTime today, string? secondFolder = null)
    {
        if (secondFolder is not null && Directory.Exists(secondFolder))
        {
            var zip = Path.Combine(secondFolder, "Audlet-backup-" + Name(today) + ".zip");
            if (!File.Exists(zip)) Create(root, zip);
            var zips = Directory.GetFiles(secondFolder, "Audlet-backup-*.zip")
                .Select(f => (Item: f, Day: Day(Path.GetFileNameWithoutExtension(f)["Audlet-backup-".Length..]))).Where(z => z.Day is not null);
            foreach (var old in Pruned(zips.Select(z => (z.Item, z.Day!.Value)), today)) File.Delete(old);
        }
        var folder = Path.Combine(DailyFolder(root), Name(today));
        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);
            foreach (var name in Files)
            {
                var path = Path.Combine(root, name);
                if (File.Exists(path)) File.Copy(path, Path.Combine(folder, name), overwrite: true);
            }
        }
        foreach (var old in Pruned(DailyCopies(root), today))
            Directory.Delete(old, recursive: true);
    }
}
