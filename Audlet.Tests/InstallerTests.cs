using System.Text.RegularExpressions;
using Audlet.Data;
using Audlet.Library;

namespace Audlet.Tests;

// The installer offers Audlet in Open with for the audio types it reads, and for no others.
public class InstallerTests
{
    private static string Script()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir.FullName, "Audlet.sln"))) dir = dir.Parent!;
        return File.ReadAllText(Path.Combine(dir.FullName, "tools", "installer.iss"));
    }

    [Fact]
    public void TheInstallerRegistersTheAudioTypesAudletReads()
    {
        var list = Regex.Match(Script(), @"^#dim AudioTypes\[(\d+)\] \{(.*)\}\r?$", RegexOptions.Multiline);
        var types = Regex.Matches(list.Groups[2].Value, "\"([^\"]*)\"").Select(m => m.Groups[1].Value).ToList();

        Assert.Equal(AudioExtensions.Audio.Order(), types.Order());
        Assert.Equal(types.Count, int.Parse(list.Groups[1].Value));
    }

    // The released app names its start-up entry after itself, and uninstalling takes that entry away, with the state
    // Windows keeps for it.
    [Fact]
    public void UninstallingRemovesTheStartUpEntryTheAppWrites()
    {
        var script = Script();
        Assert.Matches("(?m)^#define AppName \"" + Regex.Escape(StartWithWindows.NameFor(null)) + "\"\r?$", script);
        foreach (var key in new[] { StartWithWindows.RunKey, StartWithWindows.ApprovedKey })
            Assert.Matches("(?m)^Root: HKCU; Subkey: \"" + Regex.Escape(key) + "\"; ValueType: none; ValueName: \"\\{#AppName}\"; Flags: [a-z ]*\\buninsdeletevalue\\b", script);
    }
}
