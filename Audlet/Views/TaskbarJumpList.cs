using System.Windows.Shell;
using Audlet.Library;
using Audlet.Player;
using Audlet.ViewModels;

namespace Audlet.Views;

// The jump list on the taskbar button and the Start menu entry: Play or pause, then the books played last under Recent
// books. Each item starts this exe with a command line, which a running copy takes over, so it works whether Audlet runs,
// waits in the tray or is closed. While the listener has turned off showing recently opened items, Windows refuses the
// books and keeps the task. No explicit AppUserModelID: Windows keys the list to the exe's path, as it does the Start menu
// shortcut and any pin made before.
public sealed class TaskbarJumpList
{
    private const string Category = "Recent books";
    private readonly MainViewModel _vm;
    private readonly JumpList _list = new();
    private readonly HashSet<string> _removed = [];   // arguments of books the listener took off the list, honoured for this run
    private string? _shown;

    public TaskbarJumpList(MainViewModel vm)
    {
        _vm = vm;
        _list.JumpItemsRemovedByUser += (_, e) => _removed.UnionWith(e.RemovedItems.OfType<JumpTask>().Select(t => t.Arguments));
        vm.LibraryChanged += Update;   // after every scan, so a book removed or gone missing leaves the list
        vm.Controller.PropertyChanged += (_, e) => { if (e.PropertyName is nameof(PlaybackController.IsPlaying) or nameof(PlaybackController.CurrentBook)) Update(); };
        Update();
    }

    private void Update()
    {
        var books = RecentBooks.Of(_vm.Store.Library.Books).Where(b => !_removed.Contains(RecentBooks.Argument(b))).ToList();
        var shown = string.Join("\n", books.Select(b => RecentBooks.Argument(b) + RecentBooks.Title(b)));
        if (shown == _shown) return;   // a pause or a play of the same book changes nothing, and writes nothing
        _shown = shown;
        _list.JumpItems.Clear();
        _list.JumpItems.Add(new JumpTask { Title = "Play or pause", Description = "Play or pause the book that is loaded", Arguments = OpenedPaths.PlayPauseSwitch });
        foreach (var b in books)
            _list.JumpItems.Add(new JumpTask { Title = RecentBooks.Title(b), Description = "Play from where you left off", Arguments = RecentBooks.Argument(b), CustomCategory = Category });
        _list.Apply();
    }
}
