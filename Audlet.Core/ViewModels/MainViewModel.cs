using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Audlet.Data;
using Audlet.Library;
using Audlet.Player;

namespace Audlet.ViewModels;

public enum Section { Library, Started, New, Finished, Queue, RecentlyAdded, NearlyDone, Paused, Bookmarks, Statistics, Settings, NowPlaying }

public sealed partial class MainViewModel : ObservableObject
{
    public AppStore Store { get; }
    public PlaybackController Controller { get; }
    public CoverCache Covers { get; }
    public IShell Shell { get; }
    public StartWithWindows? StartWithWindows { get; init; }   // the app's entry in the real registry; none in a test that does not ask for one
    public Func<string, string?> FinalPath { get; init; } = OpenedPaths.FinalPath;   // Windows' own; a test's answers as slowly as it likes

    [ObservableProperty] private Section _section = Section.Library;
    [ObservableProperty] private bool _isScanning;
    [ObservableProperty] private string _scanStatus = "";
    [ObservableProperty] private string? _toast;
    [ObservableProperty] private bool _firstRun;
    [ObservableProperty] private UpdateInfo? _update;
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(OpenUpdateCommand))] private bool _updateBusy;
    [ObservableProperty] private string _updateLabel = "Download";
    [ObservableProperty] private bool _miniPlayer;   // the small window on top of the others shows in place of the main one

    public event Action? LibraryChanged;
    public event Action<bool>? HotkeysToggled;
    public event Action? HotkeysChanged;
    public void ReloadHotkeys() => HotkeysChanged?.Invoke();

    public void SetHotkeys(bool on) { Store.Settings.GlobalHotkeys = on; HotkeysToggled?.Invoke(on); }

    public MainViewModel(AppStore store, PlaybackController controller, CoverCache covers, IShell shell)
    {
        Store = store; Controller = controller; Covers = covers; Shell = shell;
        FirstRun = store.Settings.RootFolders.Count == 0 && store.Settings.LooseFiles.Count == 0;
        controller.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PlaybackController.Toast) && controller.Toast is { } t) ShowToast(t);
            // Now Playing shows a loaded book, so it closes when the book leaves the library.
            if (e.PropertyName == nameof(PlaybackController.CurrentBook) && controller.CurrentBook is null && Section == Section.NowPlaying) Section = Section.Library;
        };
        if (store.LoadNotice is { } notice) ShowToast(notice);
    }

    public async Task CheckForUpdatesAsync()
    {
        if (!Store.Settings.CheckForUpdates) return;
        await Task.Delay(3000);   // let the window settle first
        Update = await UpdateChecker.CheckAsync();
    }

    private bool CanOpenUpdate() => !UpdateBusy;

    // The installer is fetched and checked against the size and checksum GitHub publishes before it is started.
    [RelayCommand(CanExecute = nameof(CanOpenUpdate))]
    private async Task OpenUpdate()
    {
        if (Update is null) return;
        if (Update.InstallerUrl is null) { OpenPage(Update.PageUrl); return; }
        UpdateBusy = true; UpdateLabel = "Downloading...";
        try
        {
            var path = await UpdateChecker.DownloadInstallerAsync(Update, AppPaths.Root);
            // The installer may end Audlet without the usual save on exit, so the place is saved first.
            Controller.Pause();
            Store.SaveNow();
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
            Update = null;
        }
        catch (Exception ex)
        {
            ErrorLog.Write(AppPaths.Root, "update", ex);
            ShowToast("Could not download the update: " + ex.Message);
            OpenPage(Update.PageUrl);
        }
        finally { UpdateBusy = false; UpdateLabel = "Download"; }
    }

    private static void OpenPage(string url) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
    [RelayCommand] private void DismissUpdate() => Update = null;

    [RelayCommand] public void ToggleNowPlaying() => Section = Section == Section.NowPlaying ? Section.Library : Section.NowPlaying;

    private bool _rescanAgain;

    // A scan reads the folder lists as it begins, so a rescan asked for while one runs, as when a folder is added or
    // removed, has it go round once more when it ends, however many were asked for.
    [RelayCommand]
    public async Task RescanAsync()
    {
        if (IsScanning) { _rescanAgain = true; return; }
        IsScanning = true;
        try
        {
            var library = Store.Library;
            var progress = new Progress<string>(p => ScanStatus = Path.GetFileName(p));
            do
            {
                _rescanAgain = false;
                var roots = Store.Settings.RootFolders.ToList();
                var loose = Store.Settings.LooseFiles.ToList();
                var scanned = await Task.Run(() => new LibraryScanner(MetadataReader.Read).Scan(roots, progress, loose));
                if (Store.Library != library) return;   // a restore has read a backup in and Audlet is restarting: the scan belongs to the old library
                if (_rescanAgain) continue;   // read before the folders changed: merged, it would bring back a removed folder's books or a renamed book's old name
                foreach (var (from, to) in LibraryMerger.Merge(Store.Library.Books, scanned, roots, loose))
                    Store.Settings.BookMoved(from, to);
                Controller.UnloadIfRemoved();   // the merge drops a book with nothing to lose once its folder has left Settings
                SeriesInfo.Label(Store.Library.Books);
                await Task.Run(() =>
                {
                    foreach (var b in Store.Library.Books.Where(b => !b.Missing))
                    {
                        // A cover path that no longer exists (the cache folder moved, or the file was cleaned up) is rebuilt.
                        if (b.CoverPath is not null && !File.Exists(b.CoverPath)) b.CoverPath = null;
                        b.CoverPath ??= Covers.Ensure(b);
                    }
                });
                // Written on a worker thread from a copy taken here, so the UI thread stays free and may change lists meanwhile.
                await Store.SaveCopyAsync();
            } while (_rescanAgain);
        }
        finally { IsScanning = false; ScanStatus = ""; }
        FirstRun = Store.Settings.RootFolders.Count == 0 && Store.Settings.LooseFiles.Count == 0;
        LibraryChanged?.Invoke();
    }

    // Dropped folders become root folders; dropped audio files become standalone books.
    public async Task AddDroppedAsync(IEnumerable<string> paths)
    {
        var added = 0;
        var dropped = paths.ToList();
        // Away from the window: a share that is offline takes its timeout, 20 s and more, to say a path is not there.
        var kinds = await Task.Run(() => dropped.Select(p => (Folder: Directory.Exists(p), File: AudioExtensions.IsAudio(p) && File.Exists(p))).ToList());
        for (var i = 0; i < dropped.Count; i++)
        {
            var path = dropped[i];
            if (kinds[i].Folder)
            {
                if (Store.Settings.RootFolders.Contains(path, StringComparer.OrdinalIgnoreCase)) continue;
                Store.Settings.RootFolders.Add(path); added++;
            }
            else if (kinds[i].File)
            {
                if (Store.Settings.LooseFiles.Contains(path, StringComparer.OrdinalIgnoreCase)) continue;
                Store.Settings.LooseFiles.Add(path); added++;
            }
        }
        if (added == 0) { ShowToast("Nothing to add: drop folders or audio files"); return; }
        FirstRun = false;
        Store.SaveSoon();
        await RescanAsync();
        ShowToast(added == 1 ? "Added 1 item to the library" : "Added " + added + " items to the library");
    }

    // A launch, this copy's own or a later one handed over to it. Windows' start at sign-in does nothing more, while
    // Audlet runs or as it starts. Play or pause acts on the loaded book where the window is, even hidden in the tray.
    // Any other launch opens its paths. True when the window should come to the front.
    public bool Take(Launch launch)
    {
        if (launch.Startup) return false;
        if (launch.PlayPause && Controller.CurrentBook is not null) { Controller.TogglePlay(); return false; }
        _ = OpenAsync(launch.Paths);
        return true;
    }

    // Paths opened with Audlet, from Explorer's Open with or a command line, each first read by OpenedPaths.Parse. A file of
    // a book the library has opens that book at its saved place; another audio file joins the library as a dropped one
    // does. The first path that leads to a book plays it.
    private int _opened, _played;   // launches counted on the UI thread, and the last of them that played a book
    public async Task OpenAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        var opened = ++_opened;
        List<string> roots = [.. Store.Settings.RootFolders], loose = [.. Store.Settings.LooseFiles];
        // Away from the window: a share that is offline takes its timeout, 20 s and more, to say a file is not there.
        var found = await Task.Run(() => paths.Select(p => OpenedPaths.Look(p, roots, loose, FinalPath)).ToList());
        var steps = found.Select(f => OpenedPaths.Decide(f, Store.Library.Books, Store.Settings.RootFolders)).ToList();
        var add = found.Where((_, i) => steps[i] == OpenStep.Add).Select(f => f.Path).ToList();
        if (add.Count > 0) await AddDroppedAsync(add);
        else if (steps.Contains(OpenStep.Scan)) await RescanAsync();
        while (IsScanning) await Task.Delay(50);   // a scan already running when this one was asked for goes round again for it
        if (opened < _played) return;   // a launch after this one has played its book, so the last opened wins; this one's files are in the library
        var book = found.Select(f => OpenedPaths.BookOf(f.Path, Store.Library.Books)).FirstOrDefault(b => b is { Missing: false });
        if (book is null) { ShowToast("Cannot open " + Path.GetFileName(paths[0])); return; }
        _played = opened;
        if (Controller.CurrentBook != book) Controller.LoadBook(book, play: true);
        else if (!Controller.IsPlaying) Controller.Play();   // already loaded: it goes on from where it is
        Section = Section.NowPlaying;
    }

    public async void ShowToast(string text)
    {
        Toast = text;
        await Task.Delay(2500);
        if (Toast == text) Toast = null;
    }
}
