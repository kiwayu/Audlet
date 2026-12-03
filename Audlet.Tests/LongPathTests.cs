using Audlet.Audio;
using Audlet.Tests.E2E;

namespace Audlet.Tests;

// A book deep in nested folders can lie on a path longer than the 260 characters older Windows calls accept.
public class LongPathTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-long-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => Directory.Delete(_dir, true);

    private string LongPath()
    {
        var path = Path.Combine([_dir, .. Enumerable.Repeat("A folder name of some length", 10), "01.wav"]);
        Assert.True(path.Length >= 300, $"the path is {path.Length} characters");
        AppSession.WriteTone(path, 1, 440);
        return path;
    }

    [Fact]
    public void AFileOnALongPathOpensAndPlays()
    {
        var path = LongPath();
        using var player = new BassPlayer();

        Assert.True(player.Open(path));
        Assert.Equal(1, player.DurationSec, 1);
    }
}
