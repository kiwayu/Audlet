using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Audlet.Library;
using Audlet.Models;

namespace Audlet.ViewModels;

public sealed partial class LibraryViewModel : ObservableObject, IDisposable
{
    private readonly MainViewModel _main;
    private readonly Section _section;

    // The books the section lists, in order, and the same books as the view shows them: under headings when grouped.
    public IReadOnlyList<Book> Books { get; private set; } = [];
    public ObservableCollection<object> Entries { get; } = [];
    public IReadOnlyList<SortMode> SortModes { get; } = Enum.GetValues<SortMode>();
    public IReadOnlyList<GroupMode> GroupModes { get; } = Enum.GetValues<GroupMode>();
    public string Heading => _section switch { Section.Started => "Started", Section.New => "New", Section.Finished => "Finished", Section.Queue => "Queue", Section.RecentlyAdded => "Recently added", Section.NearlyDone => "Nearly done", Section.Paused => "Paused", _ => "Library" };

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private SortMode _sort;
    [ObservableProperty] private GroupMode _groupBy;
    [ObservableProperty] private bool _listView;   // rows rather than cards

    // The one line an empty list shows instead of a blank page; null while it lists books.
    public string? EmptyText => Books.Count > 0 ? null
        : !string.IsNullOrWhiteSpace(Search) ? $"No books match \"{Search.Trim()}\""
        : _main.Store.Library.Books.Count == 0 ? "Drop a folder of audiobooks on this window, or add one with Browse in Settings"
        : _section == Section.Queue ? "The queue is empty" : "No books here";

    public LibraryViewModel(MainViewModel main, Section section)
    {
        _main = main; _section = section;
        _sort = main.Store.Settings.SortMode;
        _groupBy = main.Store.Settings.GroupBy;
        _listView = main.Store.Settings.ListView;
        main.LibraryChanged += Refresh;
        Refresh();
    }

    // The view model outlives its view unless it lets go of the main view model.
    public void Dispose() => _main.LibraryChanged -= Refresh;

    partial void OnSearchChanged(string value) => Refresh();
    partial void OnSortChanged(SortMode value) { _main.Store.Settings.SortMode = value; _main.Store.SaveSoon(); Refresh(); }
    partial void OnGroupByChanged(GroupMode value) { _main.Store.Settings.GroupBy = value; _main.Store.SaveSoon(); Refresh(); }
    partial void OnListViewChanged(bool value) { _main.Store.Settings.ListView = value; _main.Store.SaveSoon(); }

    public void Refresh()
    {
        IEnumerable<Book> q = _main.Store.Library.Books;
        q = _section switch
        {
            Section.Started => q.Where(b => b.State == BookState.Started),
            Section.New => q.Where(b => b.State == BookState.New),
            Section.Finished => q.Where(b => b.State == BookState.Finished),
            Section.RecentlyAdded => q.Where(b => Shelves.RecentlyAdded(b, DateTime.UtcNow)),
            Section.NearlyDone => q.Where(Shelves.NearlyDone),
            Section.Paused => q.Where(b => Shelves.Paused(b, DateTime.UtcNow)),
            Section.Queue => _main.Store.Settings.Queue
                .Select(id => _main.Store.Library.Books.FirstOrDefault(b => b.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
                .Where(b => b is not null)!,
            _ => q,
        };
        if (!string.IsNullOrWhiteSpace(Search))
            q = q.Where(b => b.Title.Contains(Search, StringComparison.OrdinalIgnoreCase) || b.Author.Contains(Search, StringComparison.OrdinalIgnoreCase)
                             || b.Narrator?.Contains(Search, StringComparison.OrdinalIgnoreCase) == true);
        if (_section != Section.Queue)
            q = Sort switch
            {
                SortMode.Title => q.OrderBy(b => b.Title, StringComparer.CurrentCultureIgnoreCase),
                SortMode.Author => q.OrderBy(b => b.Author, StringComparer.CurrentCultureIgnoreCase).ThenBy(b => b.Title),
                SortMode.Series => q.OrderBy(b => b.Series ?? b.Title, StringComparer.CurrentCultureIgnoreCase).ThenBy(b => b.SeriesIndex ?? 0).ThenBy(b => b.Title),
                SortMode.Length => q.OrderByDescending(b => b.TotalDurationSec),
                SortMode.DateAdded => q.OrderByDescending(b => b.AddedUtc),
                _ => q.OrderByDescending(b => b.LastPlayedUtc ?? DateTime.MinValue).ThenBy(b => b.Title),
            };
        Books = q.ToList();
        Entries.Clear();
        foreach (var entry in BookGroups.Arrange(Books, GroupBy)) Entries.Add(entry);
        OnPropertyChanged(nameof(EmptyText));
    }

    [RelayCommand] private void Open(Book b) { _main.Controller.LoadBook(b, play: true); _main.Section = Section.NowPlaying; }
    [RelayCommand] private void MarkNew(Book b) { _main.Controller.MarkState(b, BookState.New); Refresh(); }
    [RelayCommand] private void MarkStarted(Book b) { _main.Controller.MarkState(b, BookState.Started); Refresh(); }
    [RelayCommand] private void MarkFinished(Book b) { _main.Controller.MarkState(b, BookState.Finished); Refresh(); }
    [RelayCommand] private void AddToQueue(Book b) { if (!_main.Store.Settings.Queue.Contains(b.Id)) _main.Store.Settings.Queue.Add(b.Id); _main.Store.SaveSoon(); _main.ShowToast("Added to queue"); Refresh(); }
    [RelayCommand] private void RemoveFromQueue(Book b) { _main.Store.Settings.Queue.Remove(b.Id); _main.Store.SaveSoon(); Refresh(); }
    [RelayCommand] private void OpenFolder(Book b) => Process.Start("explorer.exe", Directory.Exists(b.Id) ? b.Id : Path.GetDirectoryName(b.Id)!);

    // A rescan keeps a missing book that has a saved place; only this takes it out. Its card shows the command only then.
    [RelayCommand]
    private void RemoveFromLibrary(Book b)
    {
        if (!_main.Shell.Confirm("Remove this book from the library? Its saved place and bookmarks will be removed. The files stay on disk.", "Remove from library", cancelByDefault: true)) return;
        _main.Store.Library.Books.Remove(b);
        _main.Controller.UnloadIfRemoved();
        _main.Store.Settings.Queue.RemoveAll(id => id.Equals(b.Id, StringComparison.OrdinalIgnoreCase));
        _main.Store.SaveSoon();
        Refresh();
    }
    [RelayCommand] private async Task Rescan() => await _main.RescanAsync();

    private string? RootOf(string id) =>
        _main.Store.Settings.RootFolders.FirstOrDefault(r => id.StartsWith(r.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));

    private static bool ValidName(string name) => name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    private async Task RelocateAsync(Book b, Func<Book, string> move)
    {
        var wasLoose = _main.Store.Settings.LooseFiles.Contains(b.Id, StringComparer.OrdinalIgnoreCase);
        var roots = _main.Store.Settings.RootFolders;
        var asRoot = roots.FindIndex(r => r.TrimEnd(Path.DirectorySeparatorChar).Equals(b.Id, StringComparison.OrdinalIgnoreCase));   // a dropped book folder
        var oldId = b.Id;
        try { move(b); }
        catch (Exception ex) { _main.ShowToast(ex.Message); return; }
        if (wasLoose) { _main.Store.Settings.LooseFiles.Remove(oldId); _main.Store.Settings.LooseFiles.Add(b.Id); }
        if (asRoot >= 0) roots[asRoot] = b.Id;
        _main.Store.Settings.BookMoved(oldId, b.Id);
        _main.Store.SaveSoon();
        await _main.RescanAsync();
    }

    [RelayCommand]
    private async Task Rename(Book b)
    {
        var name = _main.Shell.Ask("Rename", "New name for this book", b.Title);
        if (name is null || name == b.Title) return;
        if (!ValidName(name)) { _main.ShowToast("That name contains characters Windows does not allow"); return; }
        await RelocateAsync(b, x => BookMover.Rename(x, name));
    }

    [RelayCommand]
    private async Task MoveToFolder(Book b)
    {
        var root = RootOf(b.Id) ?? Path.GetDirectoryName(b.Id)!;
        if (_main.Shell.PickFolder("Move into which folder? You can create one here.", root) is not { } folder) return;
        if (RootOf(folder + Path.DirectorySeparatorChar) is null && !_main.Store.Settings.RootFolders.Contains(folder, StringComparer.OrdinalIgnoreCase))
        { _main.ShowToast("Choose a folder inside one of your library folders"); return; }
        if (folder.StartsWith(b.Id + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) { _main.ShowToast("Cannot move a book into itself"); return; }
        await RelocateAsync(b, x => BookMover.MoveInto(x, folder));
    }

    [RelayCommand]
    private void NewFolder()
    {
        var root = _main.Store.Settings.RootFolders.FirstOrDefault();
        if (root is null) { _main.ShowToast("Add a library folder first"); return; }
        var name = _main.Shell.Ask("New folder", "Folder name, for example a genre or an author");
        if (name is null) return;
        if (!ValidName(name)) { _main.ShowToast("That name contains characters Windows does not allow"); return; }
        var path = Path.Combine(root, name);
        if (Directory.Exists(path)) { _main.ShowToast("That folder already exists"); return; }
        Directory.CreateDirectory(path);
        _main.ShowToast("Created " + name + ". Right-click a book and choose Move to folder to fill it.");
    }

    [RelayCommand]
    private async Task FindCover(Book b)
    {
        if (!_main.Store.Settings.AllowCoverLookup) { _main.ShowToast("Online cover lookup is switched off in Settings"); return; }
        if (_main.Shell.FindCover(b.Title, b.Author) is not { } found) return;
        var (pick, applyDescription) = found;
        try
        {
            var bytes = await CoverSearch.DownloadAsync(pick.ImageUrl);
            _main.Covers.Replace(b, bytes);
            b.CoverPath = _main.Covers.PathFor(b);
            if (applyDescription && !string.IsNullOrWhiteSpace(pick.Description)) b.Description = pick.Description.Trim();
            _main.Controller.CoverReplaced(b);
            _main.Store.SaveSoon();
            _main.ShowToast("Cover updated from " + pick.Source);
            Refresh();
        }
        catch (Exception ex) { _main.ShowToast("Could not fetch that cover: " + ex.Message); }
    }

    [RelayCommand]
    private void SetCover(Book b)
    {
        if (_main.Shell.PickFile(null, "Images|*.jpg;*.jpeg;*.png;*.webp") is not { } file) return;
        try { _main.Covers.Replace(b, file); }
        catch (Exception) { _main.ShowToast("Could not use that image as a cover"); return; }   // damaged, or not the image its name says
        b.CoverPath = _main.Covers.PathFor(b);
        _main.Controller.CoverReplaced(b);
        _main.Store.SaveSoon();
        Refresh();
    }
}
