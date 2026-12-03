namespace Audlet.Data;

public static class AppPaths
{
    // AUDLET_DATA_DIR overrides the store location, which keeps test runs away from real data.
    public static string Root { get; } =
        Environment.GetEnvironmentVariable("AUDLET_DATA_DIR") is { Length: > 0 } dir ? dir :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Audlet");

    public static string Covers => Path.Combine(Root, "covers");

    // Earlier builds stored data under the old app name; carry it over once. Never into a folder set with AUDLET_DATA_DIR,
    // which would move the real data into a throwaway one.
    public static void MigrateLegacy() =>
        MigrateLegacy(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Environment.GetEnvironmentVariable("AUDLET_DATA_DIR"));

    public static void MigrateLegacy(string localAppData, string? dataDir)
    {
        if (dataDir is { Length: > 0 }) return;
        var old = Path.Combine(localAppData, "WindowsAudiobookPlayer");
        var root = Path.Combine(localAppData, "Audlet");
        if (Directory.Exists(old) && !Directory.Exists(root)) Directory.Move(old, root);
    }
}
