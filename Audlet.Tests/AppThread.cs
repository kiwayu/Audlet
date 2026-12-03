using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Audlet.Audio;
using Audlet.Data;
using Audlet.Library;
using Audlet.Player;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// One thread holds the application object and the app's resources, as the window's thread does, so a test can build the
// real views off screen and their resource lookups resolve. A plain Application: Audlet.App would start the app itself.
internal static class AppThread
{
    private static readonly Lazy<Dispatcher> Dispatcher = new(Start);

    private static Dispatcher Start()
    {
        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(new Uri("/Audlet;component/Views/Glass.xaml", UriKind.Relative)));
            ready.Set();
            System.Windows.Threading.Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        return dispatcher!;
    }

    // Runs work on that thread and waits for it; awaits inside come back to it.
    public static void Run(Func<Task> work) => Dispatcher.Value.InvokeAsync(work).Task.Unwrap().GetAwaiter().GetResult();

    // Measures, arranges and lets queued layout and loading work run, as a shown window would.
    public static void Layout(FrameworkElement view, double width, double height)
    {
        for (var i = 0; i < 3; i++)
        {
            view.Measure(new Size(width, height));
            view.Arrange(new Rect(0, 0, width, height));
            view.UpdateLayout();
            var frame = new DispatcherFrame();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => frame.Continue = false);
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }
    }

    public static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }
}

// The view models a view runs on, over an empty library in a folder of its own. Make it on the app thread.
internal sealed class TestApp : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-view-" + Guid.NewGuid().ToString("N"));
    private readonly BassPlayer _player = new() { Volume = 0 };
    public AppStore Store { get; }
    public MainViewModel Main { get; }

    public TestApp()
    {
        // Debounced saves never fire, so nothing is written after the folder is deleted.
        Store = new AppStore(Path.Combine(_dir, "data")) { DebounceMs = Timeout.Infinite };
        Store.Load();
        Main = new MainViewModel(Store, new PlaybackController(_player, Store, UiTimer.Every), new CoverCache(Path.Combine(_dir, "covers"), new WpfCoverCodec()), new QuietShell());
    }

    public string Folder(string name) => Path.Combine(_dir, name);

    public void Dispose()
    {
        _player.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    // Asks nothing and opens no dialog.
    private sealed class QuietShell : IShell
    {
        public string? Ask(string title, string prompt, string initial = "") => null;
        public string? PickFolder(string title, string? initialDirectory = null) => null;
        public string? PickFile(string? title, string filter) => null;
        public string? PickSaveFile(string title, string filter, string fileName) => null;
        public (CoverCandidate Pick, bool ApplyDescription)? FindCover(string title, string author) => null;
        public bool Confirm(string text, string caption, bool cancelByDefault = false) => false;
        public void ApplyTheme(string name) { }
        public void Shutdown() { }
    }
}
