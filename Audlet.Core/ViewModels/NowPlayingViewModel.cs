using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Diagnostics;
using Audlet.Library;
using Audlet.Models;
using Audlet.Player;

namespace Audlet.ViewModels;

public sealed record ChapterRow(Chapter Chapter, int Index, string Length, bool IsCurrent, bool IsPast);
public sealed record TickMark(double Fraction, string Title, double StartSec);
public sealed record CompanionRow(string Name, string Path);

public sealed partial class NowPlayingViewModel : ObservableObject, IDisposable
{
    public MainViewModel Main { get; }
    public PlaybackController Controller => Main.Controller;
    public Settings Settings => Main.Store.Settings;
    public ObservableCollection<ChapterRow> Chapters { get; } = [];
    public ObservableCollection<TickMark> Ticks { get; } = [];
    public ObservableCollection<BookmarkRow> Bookmarks { get; } = [];
    public ObservableCollection<HistoryEntry> History { get; } = [];
    public int[] SleepChoices => Models.Settings.SleepChoices;
    public double[] SpeedChoices { get; } = [0.75, 1.0, 1.25, 1.5, 1.75, 2.0, 2.5, 3.0];   // two full rows of four

    [ObservableProperty] private string _newNote = "";
    [ObservableProperty] private double _eq0;
    [ObservableProperty] private double _eq1;
    [ObservableProperty] private double _eq2;
    [ObservableProperty] private double _eq3;
    [ObservableProperty] private double _eq4;
    [ObservableProperty] private int _pitch;
    [ObservableProperty] private double _boost;
    [ObservableProperty] private int _skipStart;
    [ObservableProperty] private int _skipEnd;

    [ObservableProperty] private string? _subtitle;
    [ObservableProperty] private bool _showSubtitles;
    private IReadOnlyList<Cue>? _cues;

    public IReadOnlyList<CompanionRow> Companions => (Controller.CurrentBook?.Companions ?? []).Where(File.Exists).Select(p => new CompanionRow(Path.GetFileName(p), p)).ToList();
    public bool HasCompanions => Companions.Count > 0;
    public bool HasSubtitles => Companions.Any(c => c.Path.EndsWith(".srt", StringComparison.OrdinalIgnoreCase));

    [RelayCommand] private void OpenCompanion(string path) { if (File.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
    [RelayCommand] private void ToggleSubtitles() { ShowSubtitles = !ShowSubtitles; UpdateSubtitle(); }

    // Cue times are taken against the whole book, which is what a subtitle file for a single M4B carries.
    private void UpdateSubtitle()
    {
        if (!ShowSubtitles) { Subtitle = null; return; }
        if (_cues is null && Companions.FirstOrDefault(c => c.Path.EndsWith(".srt", StringComparison.OrdinalIgnoreCase)) is { } srt)
        {
            try { _cues = Srt.Parse(File.ReadAllText(srt.Path)); } catch (Exception) { _cues = []; }
        }
        Subtitle = _cues is null ? null : Srt.At(_cues, Controller.BookPositionSec);
    }

    public bool IsBookMode => Settings.PositionMode == PositionMode.Book;
    public double ShownPosition => IsBookMode ? Controller.BookPositionSec : Controller.PositionSec;
    public double ShownTotal => IsBookMode ? Controller.BookTotalSec : Controller.FileDurationSec;
    public string FinishText => TimeText.Finish(Controller.BookTotalSec - Controller.BookPositionSec, Controller.Speed, DateTime.UtcNow, TimeZoneInfo.Local);
    public string ChapterLabel => Controller.CurrentChapter is { } c && Controller.CurrentBook is { } b
        ? "Chapter " + (b.Chapters.IndexOf(c) + 1) + " of " + b.Chapters.Count : "";
    public string SleepLabel => Controller.SleepActive
        ? (Controller.SleepRemaining > TimeSpan.Zero ? TimeText.Format(Controller.SleepRemaining.TotalSeconds) : "chapter")
        : "Sleep";
    public string SleepStatus => Controller.SleepActive
        ? (Controller.SleepRemaining > TimeSpan.Zero ? "Pauses in " + TimeText.Format(Controller.SleepRemaining.TotalSeconds) : "Pauses at end of chapter")
        : "Sleep timer off";

    public NowPlayingViewModel(MainViewModel main)
    {
        Main = main;
        var b = Controller.CurrentBook;
        var eq = b?.EqBands ?? Settings.DefaultEqBands;
        _eq0 = eq[0]; _eq1 = eq[1]; _eq2 = eq[2]; _eq3 = eq[3]; _eq4 = eq[4];
        _pitch = b?.PitchSemitones ?? 0; _boost = Settings.BoostDb; _skipStart = b?.SkipStartSec ?? 0; _skipEnd = b?.SkipEndSec ?? 0;
        Controller.PropertyChanged += OnControllerChanged;
        main.LibraryChanged += OnLibraryChanged;
        RebuildChapters(); RebuildLists(); RebuildTicks();
    }

    // MainWindow disposes the view model of the section it leaves; until then the player and the library hold on to it.
    public void Dispose() { Controller.PropertyChanged -= OnControllerChanged; Main.LibraryChanged -= OnLibraryChanged; }

    // A rescan fills in the open book's author, narrator and the rest, and a book raises no change of its own: what the
    // view shows of it is read again.
    private void OnLibraryChanged() => OnPropertyChanged(nameof(Controller));

    private void OnControllerChanged(object? o, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PlaybackController.PositionSec) or nameof(PlaybackController.BookPositionSec))
        { OnPropertyChanged(nameof(ShownPosition)); OnPropertyChanged(nameof(ShownTotal)); if (ShowSubtitles) UpdateSubtitle(); }
        if (e.PropertyName is nameof(PlaybackController.CurrentBook))
        { _cues = null; Subtitle = null; OnPropertyChanged(nameof(Companions)); OnPropertyChanged(nameof(HasCompanions)); OnPropertyChanged(nameof(HasSubtitles)); }
        if (e.PropertyName is nameof(PlaybackController.CurrentChapter) or nameof(PlaybackController.CurrentBook))
        { RebuildChapters(); RebuildLists(); RebuildTicks(); OnPropertyChanged(nameof(ChapterLabel)); }
        if (e.PropertyName is nameof(PlaybackController.SleepRemaining) or nameof(PlaybackController.SleepActive))
        { OnPropertyChanged(nameof(SleepLabel)); OnPropertyChanged(nameof(SleepStatus)); }
        // The tick raises BookTotalSec four times a second, paused too, so the finish time also keeps up with the clock.
        if (e.PropertyName is nameof(PlaybackController.BookPositionSec) or nameof(PlaybackController.BookTotalSec) or nameof(PlaybackController.Speed))
            OnPropertyChanged(nameof(FinishText));
    }

    private void RebuildChapters()
    {
        Chapters.Clear();
        if (Controller.CurrentBook is not { } b) return;
        var cur = Controller.CurrentChapter is { } c ? b.Chapters.IndexOf(c) : -1;
        for (var i = 0; i < b.Chapters.Count; i++)
            Chapters.Add(new ChapterRow(b.Chapters[i], i, TimeText.Format(b.Chapters[i].EndSec - b.Chapters[i].StartSec), i == cur, i < cur));
    }

    // Chapter starts as fractions of the seek bar: the current file in file mode, the whole book in book mode.
    public void RebuildTicks()
    {
        Ticks.Clear();
        if (Controller.CurrentBook is not { } b) return;
        if (IsBookMode)
        {
            var total = b.TotalDurationSec;
            if (total <= 0) return;
            var offsets = new double[b.Files.Count]; double acc = 0;
            for (var i = 0; i < b.Files.Count; i++) { offsets[i] = acc; acc += b.Files[i].DurationSec; }
            foreach (var c in b.Chapters)
            {
                var start = (c.FileIndex < offsets.Length ? offsets[c.FileIndex] : 0) + c.StartSec;
                if (start > 0) Ticks.Add(new TickMark(start / total, c.Title, start));
            }
        }
        else
        {
            var total = Controller.FileDurationSec;
            if (total <= 0) return;
            foreach (var c in b.Chapters.Where(c => c.FileIndex == Controller.FileIndex && c.StartSec > 0))
                Ticks.Add(new TickMark(c.StartSec / total, c.Title, c.StartSec));
        }
    }

    public string ChapterAtFraction(double fraction)
    {
        if (Controller.CurrentBook is not { } b) return "";
        var total = IsBookMode ? b.TotalDurationSec : Controller.FileDurationSec;
        var sec = fraction * total;
        var tick = Ticks.LastOrDefault(t => t.StartSec <= sec);
        var name = tick?.Title ?? (IsBookMode ? b.Chapters.FirstOrDefault()?.Title : b.Chapters.FirstOrDefault(c => c.FileIndex == Controller.FileIndex)?.Title) ?? "";
        return name + "  " + TimeText.Format(sec);
    }

    private void RebuildLists()
    {
        Bookmarks.Clear(); History.Clear();
        if (Controller.CurrentBook is not { } b) return;
        foreach (var x in b.Bookmarks) Bookmarks.Add(new BookmarkRow(b, x));
        foreach (var x in b.History) History.Add(x);
    }

    [RelayCommand] private void JumpToChapter(ChapterRow r) => Controller.SeekFile(r.Chapter.FileIndex, r.Chapter.StartSec, HistoryKind.Jump);
    [RelayCommand] private void JumpToBookmark(Bookmark b) => Controller.JumpToBookmark(b);
    [RelayCommand] private void DeleteBookmark(Bookmark b) { Controller.CurrentBook?.Bookmarks.Remove(b); Main.Store.SaveSoon(); RebuildLists(); }
    [RelayCommand] private void UndoTo(HistoryEntry e) => Controller.UndoTo(e);
    [RelayCommand] private void AddBookmark() { Controller.AddBookmark(NewNote.Trim()); NewNote = ""; RebuildLists(); }
    [RelayCommand] private void TogglePositionMode()
    {
        Settings.PositionMode = IsBookMode ? PositionMode.File : PositionMode.Book; Main.Store.SaveSoon();
        OnPropertyChanged(nameof(IsBookMode)); OnPropertyChanged(nameof(ShownPosition)); OnPropertyChanged(nameof(ShownTotal));
        RebuildTicks();
    }
    [RelayCommand] private void ToggleLock() => Controller.Locked = !Controller.Locked;
    [RelayCommand] private void SpeedPreset(double s) => Controller.SetSpeed(s);
    [RelayCommand] private void SleepPreset(int min) => Controller.StartSleep(min);
    [RelayCommand] private void SleepChapterEnd() => Controller.StartSleepUntilChapterEnd();
    [RelayCommand] private void StopSleep() => Controller.StopSleep();
    [RelayCommand] private void SeekTo(double sec) => SeekTo(sec, record: true);
    public void SeekTo(double sec, bool record) { if (IsBookMode) Controller.SeekBook(sec, record); else Controller.SeekFile(Controller.FileIndex, sec, record: record); }
    [RelayCommand] private void ResetEq() { Eq0 = Eq1 = Eq2 = Eq3 = Eq4 = 0; }
    [RelayCommand] private void SetDefaultSpeed() { Settings.DefaultSpeed = Controller.Speed; Main.Store.SaveSoon(); Main.ShowToast("Default speed set"); }
    [RelayCommand] private void SetDefaultEq() { Settings.DefaultEqBands = [Eq0, Eq1, Eq2, Eq3, Eq4]; Main.Store.SaveSoon(); Main.ShowToast("Default equalizer set"); }

    partial void OnEq0Changed(double v) => PushEq();
    partial void OnEq1Changed(double v) => PushEq();
    partial void OnEq2Changed(double v) => PushEq();
    partial void OnEq3Changed(double v) => PushEq();
    partial void OnEq4Changed(double v) => PushEq();
    private void PushEq() => Controller.SetEq([Eq0, Eq1, Eq2, Eq3, Eq4]);
    partial void OnPitchChanged(int v) => Controller.SetPitch(v);
    partial void OnBoostChanged(double v) => Controller.SetBoost(v);
    partial void OnSkipStartChanged(int v) { if (Controller.CurrentBook is { } b) { b.SkipStartSec = v; Main.Store.SaveSoon(); } }
    partial void OnSkipEndChanged(int v) { if (Controller.CurrentBook is { } b) { b.SkipEndSec = v; Main.Store.SaveSoon(); } }
}
