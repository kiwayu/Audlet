using Audlet.Data;

namespace Audlet.Tests;

// Builds from before the rename kept their data in WindowsAudiobookPlayer, beside the folder Audlet uses now.
public class LegacyDataTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "wap-legacy-" + Guid.NewGuid().ToString("N"));

    public LegacyDataTests() => Directory.CreateDirectory(Path.Combine(_base, "WindowsAudiobookPlayer"));
    public void Dispose() => Directory.Delete(_base, true);

    [Fact]
    public void TheOldDataFolderIsCarriedOver()
    {
        AppPaths.MigrateLegacy(_base, dataDir: null);

        Assert.True(Directory.Exists(Path.Combine(_base, "Audlet")));
        Assert.False(Directory.Exists(Path.Combine(_base, "WindowsAudiobookPlayer")));
    }

    // A data folder set with AUDLET_DATA_DIR is a test's or a trial's, and the real data must not move into it.
    [Fact]
    public void WithADataFolderSetForTheRunTheOldDataStaysWhereItIs()
    {
        var scratch = Path.Combine(_base, "scratch");

        AppPaths.MigrateLegacy(_base, scratch);

        Assert.True(Directory.Exists(Path.Combine(_base, "WindowsAudiobookPlayer")));
        Assert.False(Directory.Exists(scratch));
        Assert.False(Directory.Exists(Path.Combine(_base, "Audlet")));
    }
}
