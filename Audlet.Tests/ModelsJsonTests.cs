using System.Text.Json;
using Audlet.Data;
using Audlet.Models;

namespace Audlet.Tests;

public class ModelsJsonTests
{
    [Fact]
    public void BookRoundTrips()
    {
        var at = new DateTime(2026, 9, 20, 14, 3, 0, DateTimeKind.Utc);
        var book = new Book
        {
            Id = @"C:\Books\Weir\Project Hail Mary",
            Title = "Project Hail Mary",
            Author = "Andy Weir",
            Files = [new AudioFile(@"C:\Books\Weir\Project Hail Mary\01.mp3", 1800.5, "Part 1")],
            Chapters = [new Chapter("Part 1", 0, 0, 1800.5)],
            State = BookState.Started,
            PositionSec = 12.25,
            Speed = 1.25,
            EqBands = [0, 1, 2, 3, 4],
            Bookmarks = [new Bookmark(0, 10, "note", at)],
            Characters = [new Character("Rocky", "Eridian engineer")],
            History = [new HistoryEntry(HistoryKind.Jump, 0, 5, at)],
            ListenedSec = 42,
            AddedUtc = at,
        };

        var json = JsonSerializer.Serialize(book, Json.Options);
        var back = JsonSerializer.Deserialize<Book>(json, Json.Options)!;

        Assert.Equal(book.Id, back.Id);
        Assert.Equal("Started", JsonDocument.Parse(json).RootElement.GetProperty("state").GetString());
        Assert.Contains("2026-09-20T14:03:00Z", json);
        Assert.Equal(book.Files[0].Path, back.Files[0].Path);
        Assert.Equal("note", back.Bookmarks[0].Note);
        Assert.Equal(1.25, back.Speed);
        Assert.Equal(book.EqBands, back.EqBands);
        Assert.Equal(1800.5, back.TotalDurationSec);
    }

    [Fact]
    public void SettingsHaveSaneDefaults()
    {
        var s = new Settings();
        Assert.Equal(10, s.SmallRewindSec);
        Assert.Equal(60, s.BigRewindSec);
        Assert.Equal(1.0, s.DefaultSpeed);
        Assert.Equal(5, s.DefaultEqBands.Length);
        Assert.Equal(EndOfBookAction.Stop, s.EndOfBookAction);
        Assert.Empty(s.RootFolders);
    }

    // Loudness levelling came later: a settings file written before it reads as it was, with levelling off.
    [Fact]
    public void SettingsWrittenBeforeLoudnessLevellingReadAsTheyWereWithItOff()
    {
        var old = JsonSerializer.Deserialize<Settings>("""{ "skipSilence": true, "boostDb": 6, "mono": true, "balance": -0.5 }""", Json.Options)!;
        Assert.Equal((true, 6.0, true, -0.5, false), (old.SkipSilence, old.BoostDb, old.Mono, old.Balance, old.LevelLoudness));
        Assert.False(new Settings().LevelLoudness);
    }

    // The mini player's place came later: a settings file written before it reads as it was with no place, and a file
    // written before the mini player has shown holds none.
    [Fact]
    public void SettingsWrittenBeforeTheMiniPlayerReadAsTheyWereWithoutItsPlace()
    {
        var old = JsonSerializer.Deserialize<Settings>("""{ "windowLeft": 10, "windowTop": 20, "windowMaximized": true, "closeToTray": false }""", Json.Options)!;
        Assert.Equal((10.0, 20.0, true, false, (int?)null, (int?)null), (old.WindowLeft, old.WindowTop, old.WindowMaximized, old.CloseToTray, old.MiniPlayerLeft, old.MiniPlayerTop));
        Assert.DoesNotContain("miniPlayerLeft", JsonSerializer.Serialize(new Settings(), Json.Options));
        var placed = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(new Settings { MiniPlayerLeft = -1500, MiniPlayerTop = 900 }, Json.Options), Json.Options)!;
        Assert.Equal((-1500, 900), (placed.MiniPlayerLeft, placed.MiniPlayerTop));
    }

    // Book JSON has no version: a field a version does not know is skipped, and an empty one is not written. A book
    // without a narrator is written as it was before there was one, and older files read as books without one.
    [Fact]
    public void TheNarratorIsKeptAndABookWithoutOneIsWrittenAsBefore()
    {
        var json = JsonSerializer.Serialize(new Book { Id = @"C:\b\one", Narrator = "Ray Porter" }, Json.Options);
        Assert.Equal("Ray Porter", JsonSerializer.Deserialize<Book>(json, Json.Options)!.Narrator);

        var plain = JsonSerializer.Serialize(new Book { Id = @"C:\b\one", Title = "One", Author = "Andy Weir" }, Json.Options);
        Assert.DoesNotContain("narrator", plain, StringComparison.OrdinalIgnoreCase);
        var read = JsonSerializer.Deserialize<Book>(plain, Json.Options)!;
        Assert.Null(read.Narrator);
        Assert.Equal(plain, JsonSerializer.Serialize(read, Json.Options));
    }

    // The library's grouping and list view are written only once chosen: a settings file from before them reads as
    // ungrouped cards and is written back as it was, until the listener picks one.
    [Fact]
    public void TheGroupingAndListViewAreWrittenOnlyOnceChosen()
    {
        var plain = JsonSerializer.Serialize(new Settings(), Json.Options);
        Assert.DoesNotContain("groupBy", plain);
        Assert.DoesNotContain("listView", plain);
        var read = JsonSerializer.Deserialize<Settings>(plain, Json.Options)!;
        Assert.Equal((GroupMode.None, false), (read.GroupBy, read.ListView));
        Assert.Equal(plain, JsonSerializer.Serialize(read, Json.Options));

        var chosen = JsonSerializer.Serialize(new Settings { GroupBy = GroupMode.Series, ListView = true }, Json.Options);
        Assert.Contains("\"groupBy\": \"Series\"", chosen);
        var back = JsonSerializer.Deserialize<Settings>(chosen, Json.Options)!;
        Assert.Equal((GroupMode.Series, true), (back.GroupBy, back.ListView));
    }
}
