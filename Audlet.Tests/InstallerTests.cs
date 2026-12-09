using System.Text.RegularExpressions;
using Audlet.Library;

namespace Audlet.Tests;

// The installer offers Audlet in Open with for the audio types it reads, and for no others.
public class InstallerTests
{
    [Fact]
    public void TheInstallerRegistersTheAudioTypesAudletReads()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir.FullName, "Audlet.sln"))) dir = dir.Parent!;
        var script = File.ReadAllText(Path.Combine(dir.FullName, "tools", "installer.iss"));

        var list = Regex.Match(script, @"^#dim AudioTypes\[(\d+)\] \{(.*)\}\r?$", RegexOptions.Multiline);
        var types = Regex.Matches(list.Groups[2].Value, "\"([^\"]*)\"").Select(m => m.Groups[1].Value).ToList();

        Assert.Equal(AudioExtensions.Audio.Order(), types.Order());
        Assert.Equal(types.Count, int.Parse(list.Groups[1].Value));
    }
}
