using ATL;
using Audlet.Models;

namespace Audlet.Library;

public static class MetadataReader
{
    public static FileMeta Read(string path)
    {
        try
        {
            var track = new Track(path);
            var duration = track.DurationMs > 0 ? track.DurationMs / 1000.0 : track.Duration;
            var chapters = track.Chapters?
                .Where(c => c.EndTime > c.StartTime)
                .Select(c => new Chapter(c.Title ?? "", 0, c.StartTime / 1000.0, c.EndTime / 1000.0))
                .ToList() ?? [];
            if (chapters.Count == 1) chapters = [];
            double? part = double.TryParse(track.SeriesPart, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sp) ? sp : null;
            return new FileMeta(duration, Nul(track.Title), Nul(track.Album), Nul(track.Artist) ?? Nul(track.AlbumArtist), chapters, Nul(track.SeriesTitle), part, Narrator(track));
        }
        catch (Exception)
        {
            return new FileMeta(0, null, null, null, []);
        }
    }

    public static byte[]? ReadEmbeddedCover(string path)
    {
        try
        {
            var pic = new Track(path).EmbeddedPictures.FirstOrDefault();
            return pic?.PictureData is { Length: > 0 } data ? data : null;
        }
        catch (Exception) { return null; }
    }

    // ATL reads ID3 TXXX:NARRATOR, MP4 ----:com.apple.iTunes:NARRATOR and Vorbis NARRATOR all as NARRATOR, and keeps
    // Audible's MP4 atom as ©nrt; Vorbis comments name an audiobook's reader PERFORMER. Without those, the composer:
    // Audible downloads and audiobook taggers put the narrator there, and a library of audiobooks seldom holds music
    // whose composer would show instead.
    private static readonly string[] NarratorFields = ["NARRATOR", "©nrt", "PERFORMER"];

    private static string? Narrator(Track track) =>
        NarratorFields.Select(f => Nul(track.AdditionalFields.FirstOrDefault(kv => kv.Key.Equals(f, StringComparison.OrdinalIgnoreCase)).Value))
            .FirstOrDefault(n => n is not null) ?? Nul(track.Composer);

    private static string? Nul(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
