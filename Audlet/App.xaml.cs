using System.Windows;
using Audlet.Audio;
using Audlet.Data;
using Audlet.Library;
using Audlet.Player;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet;

public partial class App : Application
{
    private PlaybackController? _controller;
    private MainViewModel? _vm;
    private SingleInstance? _instance;
    private AppStore? _store;   // set once loaded: a save before that would write an empty library over the real one
    private bool _started, _toldOfError;
    private readonly HashSet<string> _errors = [];   // the errors of this run, so a repeating one is saved for and written once

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var launch = OpenedPaths.Parse(e.Args, Environment.CurrentDirectory);
        var startup = new StartWithWindows(new UserRegistry(), StartWithWindows.NameFor(Environment.GetEnvironmentVariable("AUDLET_DATA_DIR")), Environment.ProcessPath!);
        // Windows runs any command an entry holds. Unless this data folder's own entry starts this exe, a start-up launch
        // quits before it touches the data folder or the running copy.
        if (launch.Startup && !startup.StartsThis) { Shutdown(); return; }
        DispatcherUnhandledException += (_, a) =>
        {
            var message = ErrorLog.WriteAndSave(AppPaths.Root, "ui", a.Exception, SaveOnUiThread(), _errors);
            if (!_started) return;   // an error while starting still ends the app, as there is nothing yet to keep running
            a.Handled = true;
            if (_toldOfError) return;
            _toldOfError = true;
            MessageBox.Show(message, "Audlet", MessageBoxButton.OK, MessageBoxImage.Error);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, a) => { if (a.ExceptionObject is Exception ex) ErrorLog.WriteAndSave(AppPaths.Root, "app", ex, SaveOnUiThread(), _errors); };
        TaskScheduler.UnobservedTaskException += (_, a) => { ErrorLog.WriteAndSave(AppPaths.Root, "task", a.Exception, SaveOnUiThread(), _errors); a.SetObserved(); };
        // Close to tray is on by default, so a second launch from the Start menu is common; it shows this copy instead.
        // A file opened with Audlet from Explorer comes as an argument, and a second launch hands it to this copy.
        try { _instance = SingleInstance.Claim(AppPaths.Root, TimeSpan.FromSeconds(10), launch.Args); }
        catch (UnauthorizedAccessException)
        {
            // A copy run as administrator takes no files from one that is not, which may not even reach it. At sign-in nothing shows.
            if (!launch.Startup) MessageBox.Show("Audlet is already running as administrator, so it cannot open anything from here. Close it and start Audlet again, or start this one as administrator too.",
                "Audlet", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }
        if (_instance is null) { Shutdown(); return; }
        var missing = NativeLibraries.Missing();
        if (missing.Count > 0)
        {
            var nl = Environment.NewLine;
            MessageBox.Show("Missing audio libraries next to the app:" + nl + string.Join(nl, missing) + nl + nl + "Run tools" + Path.DirectorySeparatorChar + "get-bass.ps1 and start again.",
                "Audlet", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
        AppPaths.MigrateLegacy();
        var store = new AppStore(AppPaths.Root);
        store.Load();
        _store = store;
        try { Backup.Daily(AppPaths.Root, DateTime.Today, store.Settings.BackupFolder); } catch (Exception ex) { ErrorLog.Write(AppPaths.Root, "backup", ex); }
        // Away from the window: where the entry names an exe on a share that is offline, the disk takes its timeout to say so.
        _ = Task.Run(() => { try { startup.Heal(); } catch (Exception ex) { ErrorLog.Write(AppPaths.Root, "startup", ex); } });
        UpdateChecker.DeleteDownloads(AppPaths.Root);
        ThemeService.Start(() => store.Settings.Theme);
        var player = new BassPlayer();
        _controller = new PlaybackController(player, store, UiTimer.Every);
        _ = new MediaControls(_controller);
        var devices = new DeviceWatcher(player, UiTimer.Every);
        devices.DeviceLost += () => { if (store.Settings.PauseOnDeviceLoss) _controller!.PauseForDeviceLoss(); };
        _vm = new MainViewModel(store, _controller, new CoverCache(AppPaths.Covers, new WpfCoverCodec()), new WpfShell()) { StartWithWindows = startup };
        var window = new MainWindow { DataContext = _vm };
        MainWindow = window;
        // At sign-in no window comes up over the desktop: Audlet waits in the tray, or minimised when closing quits.
        if (launch.Startup) window.ShowQuietly(toTray: store.Settings.CloseToTray); else window.Show();
        _instance.OnOpenRequested(HandedOver);
        _ = new TaskbarJumpList(_vm);
        if (store.Settings.LastBookId is { } id && store.Library.Books.FirstOrDefault(b => b.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) is { } last)
        {
            _controller.LoadBook(last, play: false);
            _vm.Section = Section.NowPlaying;
        }
        if (!_vm.FirstRun) _ = _vm.RescanAsync();
        _vm.Take(launch);
        _ = _vm.CheckForUpdatesAsync();
        _started = true;
    }

    // Runs on a pool thread for each later launch, with the paths it was asked to open. At normal priority, so one that
    // comes as the app quits waits behind the quit and is not taken; the launch then carries on in this copy's place.
    private bool HandedOver(string[] handed)
    {
        var taken = false;
        try
        {
            Dispatcher.Invoke(() =>
            {
                if (_vm!.Take(OpenedPaths.Parse(handed, AppContext.BaseDirectory))) ((MainWindow)MainWindow).Restore();
                taken = true;
            }, System.Windows.Threading.DispatcherPriority.Normal, CancellationToken.None, TimeSpan.FromSeconds(5));
        }
        catch (Exception e) when (e is OperationCanceledException or InvalidOperationException) { }
        return taken;
    }

    // The library's lists belong to the UI thread. From another thread the save waits briefly for it, and gives up if it is stuck.
    private Action? SaveOnUiThread() => _store is not { } store ? null : () =>
    {
        if (Dispatcher.CheckAccess()) store.SaveNow();
        else Dispatcher.Invoke(store.SaveNow, System.Windows.Threading.DispatcherPriority.Send, CancellationToken.None, TimeSpan.FromSeconds(2));
    };

    protected override void OnExit(ExitEventArgs e)
    {
        _controller?.Shutdown();
        _instance?.Dispose();   // after the last save, so a copy waiting to start reads it
        base.OnExit(e);
    }
}
