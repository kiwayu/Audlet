using ATL;
using Audlet.Library;

namespace Audlet.Tests;

// Where a narrator is found in a file's tags. ATL writes these MP3s with the frames audiobook taggers write: a TXXX
// frame named NARRATOR, and the composer frame TCOM.
public class MetadataReaderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-meta-" + Guid.NewGuid().ToString("N"));

    public MetadataReaderTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    // A second of silent MPEG-1 Layer III frames (128 kbit/s, 44.1 kHz, mono), tagged by tag.
    private string Mp3(Action<Track> tag)
    {
        var path = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".mp3");
        var frame = new byte[417];
        (frame[0], frame[1], frame[2], frame[3]) = (0xFF, 0xFB, 0x90, 0xC0);
        File.WriteAllBytes(path, Enumerable.Repeat(frame, 40).SelectMany(f => f).ToArray());
        var track = new Track(path) { Artist = "Andy Weir", Album = "Project Hail Mary" };
        tag(track);
        Assert.True(track.Save());
        return path;
    }

    // Each field under the name ATL gives it in every format; here each is written as a TXXX frame of that name.
    [Theory]
    [InlineData("NARRATOR")]
    [InlineData("Narrator")]
    [InlineData("©nrt")]
    [InlineData("PERFORMER")]
    public void TheNarratorFieldIsRead(string field) =>
        Assert.Equal("Ray Porter", MetadataReader.Read(Mp3(t => t.AdditionalFields[field] = "Ray Porter")).Narrator);

    [Fact]
    public void TheComposerStandsInForTheNarrator() =>
        Assert.Equal("Ray Porter", MetadataReader.Read(Mp3(t => t.Composer = "Ray Porter")).Narrator);

    [Fact]
    public void ANarratorFieldComesBeforeTheComposer() =>
        Assert.Equal("Ray Porter", MetadataReader.Read(Mp3(t => { t.AdditionalFields["NARRATOR"] = "Ray Porter"; t.Composer = "Someone Else"; })).Narrator);

    [Fact]
    public void WithNeitherThereIsNoNarrator()
    {
        var meta = MetadataReader.Read(Mp3(t => t.AdditionalFields["NARRATOR"] = " "));
        Assert.Equal(("Andy Weir", null), (meta.Artist, meta.Narrator));
    }
}
