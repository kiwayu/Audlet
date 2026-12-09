using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Diagnostics;
using Audlet.Data;
using Audlet.Library;
using Audlet.Models;
using Audlet.Views;

namespace Audlet.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private Settings S => _main.Store.Settings;
    public int[] RewindChoices => Settings.RewindChoices;
    public int[] SleepChoices => Settings.SleepChoices;
    public EndOfBookAction[] EndOfBookActions { get; } = Enum.GetValues<EndOfBookAction>();
    public IReadOnlyList<string> Themes => ThemeCatalog.Names;
    public ObservableCollection<string> RootFolders { get; }
    public ObservableCollection<string> LooseFiles { get; }
    public ObservableCollection<KeyRow> KeyRows { get; } = [];
    public ObservableCollection<KeyRow> GlobalRows { get; } = [];

    public SettingsViewModel(MainViewModel main) { _main = main; RootFolders = new(S.RootFolders); LooseFiles = new(S.LooseFiles); LoadKeys(); }

    private void LoadKeys()
    {
        KeyRows.Clear();
        foreach (var (action, label) in Keybindings.Actions) KeyRows.Add(new KeyRow(action, label) { Gesture = Keybindings.Gesture(S, action) });
        GlobalRows.Clear();
        foreach (var (action, label) in Keybindings.GlobalActions) GlobalRows.Add(new KeyRow(action, label, global: true) { Gesture = Keybindings.GlobalGesture(S, action) });
    }

    // Binding a gesture already used elsewhere takes it away from the other action, so a key never does two things.
    public void SetKey(KeyRow row, string gesture)
    {
        if (row.Global)
        {
            if (!Keybindings.IsGlobalGesture(gesture)) { _main.ShowToast("A global shortcut needs Ctrl, Alt or Win in it"); return; }
            foreach (var other in GlobalRows.Where(r => r != row && r.Gesture == gesture)) { other.Gesture = ""; S.GlobalKeys[other.Action] = ""; }
            row.Gesture = gesture; S.GlobalKeys[row.Action] = gesture;
            Apply();
            _main.ReloadHotkeys();
            return;
        }
        foreach (var other in KeyRows.Where(r => r != row && r.Gesture == gesture)) { other.Gesture = ""; S.Keys[other.Action] = ""; }
        row.Gesture = gesture; S.Keys[row.Action] = gesture;
        Apply();
    }

    [RelayCommand] private void ResetKeys() { S.Keys = Keybindings.Defaults(); S.GlobalKeys = Keybindings.GlobalDefaults(); LoadKeys(); Apply(); _main.ReloadHotkeys(); }

    public int SmallRewind { get => S.SmallRewindSec; set { S.SmallRewindSec = value; Apply(); } }
    public int BigRewind { get => S.BigRewindSec; set { S.BigRewindSec = value; Apply(); } }
    public bool ShowPrevNext { get => S.ShowPrevNextFile; set { S.ShowPrevNextFile = value; Apply(); } }
    public bool AutoRewind { get => S.AutoRewind; set { S.AutoRewind = value; Apply(); } }
    public bool CloseToTray { get => S.CloseToTray; set { S.CloseToTray = value; Apply(); } }

    // Read from the registry, not settings.json, so the box shows what Windows will do at sign-in.
    public bool StartWithWindows
    {
        get => _main.StartWithWindows?.IsOn == true;
        set
        {
            try { if (_main.StartWithWindows is { } entry) entry.IsOn = value; }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException) { _main.ShowToast("Could not change starting with Windows: " + e.Message); }
            OnPropertyChanged();   // the box goes back to what the registry holds when the change did not take
        }
    }
    public bool CheckForUpdates { get => S.CheckForUpdates; set { S.CheckForUpdates = value; Apply(); } }
    public bool CoverLookup { get => S.AllowCoverLookup; set { S.AllowCoverLookup = value; Apply(); } }
    public string BackupFolderLabel => S.BackupFolder ?? "no second folder";
    public bool GlobalHotkeys { get => S.GlobalHotkeys; set { _main.SetHotkeys(value); Apply(); } }
    public bool PauseOnDeviceLoss { get => S.PauseOnDeviceLoss; set { S.PauseOnDeviceLoss = value; Apply(); } }
    public bool SkipSilence { get => S.SkipSilence; set { S.SkipSilence = value; Apply(); } }
    public bool Mono { get => S.Mono; set { S.Mono = value; Apply(); } }
    public bool LevelLoudness { get => S.LevelLoudness; set { S.LevelLoudness = value; Apply(); } }
    public double Balance { get => S.Balance; set { S.Balance = value; Apply(); } }
    public EndOfBookAction EndOfBook { get => S.EndOfBookAction; set { S.EndOfBookAction = value; Apply(); } }
    public int SleepDefault { get => S.SleepDefaultMin; set { S.SleepDefaultMin = value; Apply(); } }
    public bool SleepFadeout { get => S.SleepFadeout; set { S.SleepFadeout = value; Apply(); } }
    public bool ScheduleEnabled { get => S.SleepSchedule.Enabled; set { S.SleepSchedule.Enabled = value; Apply(); } }
    public string ScheduleFrom { get => S.SleepSchedule.FromTime.ToString("HH:mm"); set { if (TimeOnly.TryParse(value, out var t)) { S.SleepSchedule.FromTime = t; Apply(); } } }
    public string ScheduleTo { get => S.SleepSchedule.ToTime.ToString("HH:mm"); set { if (TimeOnly.TryParse(value, out var t)) { S.SleepSchedule.ToTime = t; Apply(); } } }
    public string Theme { get => S.Theme; set { S.Theme = value; _main.Shell.ApplyTheme(value); Apply(); } }

    private void Apply() { _main.Store.SaveSoon(); _main.Controller.ApplySoundSettings(); }

    [RelayCommand]
    private async Task AddRoot()
    {
        var folder = _main.Shell.PickFolder("Choose your audiobooks folder");
        if (folder is null || S.RootFolders.Contains(folder, StringComparer.OrdinalIgnoreCase)) return;
        S.RootFolders.Add(folder); RootFolders.Add(folder);
        _main.FirstRun = false;
        await _main.RescanAsync();
    }

    // The folder's books leave the library with it, once the listener agrees when any of them has a saved place.
    [RelayCommand]
    private async Task RemoveRoot(string folder)
    {
        var others = S.RootFolders.Where(r => r != folder).ToList();
        var leaving = _main.Store.Library.Books.Where(b => LibraryMerger.IsUnder(b.Id, folder) && !others.Any(r => LibraryMerger.IsUnder(b.Id, r))
            && !S.LooseFiles.Contains(b.Id, StringComparer.OrdinalIgnoreCase)).ToList();
        var withState = leaving.Count(b => b.HasState());
        var text = withState == 1
            ? "Remove this folder? 1 book under it has a saved place or bookmarks. It will be removed from the library. The files stay on disk."
            : "Remove this folder? " + withState + " books under it have saved places or bookmarks. They will be removed from the library. The files stay on disk.";
        if (withState > 0 && !_main.Shell.Confirm(text, "Remove folder", cancelByDefault: true)) return;
        S.RootFolders.Remove(folder); RootFolders.Remove(folder);
        _main.Store.Library.Books.RemoveAll(leaving.Contains);
        _main.Controller.UnloadIfRemoved();   // now, not after the rescan: that can take a while, or wait for one already running
        await _main.RescanAsync();
    }

    // As with a folder, the book leaves with its file once the listener agrees, when it has a saved place.
    [RelayCommand]
    private async Task RemoveLoose(string file)
    {
        var leaving = _main.Store.Library.Books.Where(b => b.Id.Equals(file, StringComparison.OrdinalIgnoreCase) && !S.RootFolders.Any(r => LibraryMerger.IsUnder(b.Id, r))).ToList();
        if (leaving.Any(b => b.HasState()) && !_main.Shell.Confirm(
                "Remove this file? Its book has a saved place or bookmarks. It will be removed from the library. The file stays on disk.", "Remove file", cancelByDefault: true))
            return;
        S.LooseFiles.Remove(file); LooseFiles.Remove(file);
        _main.Store.Library.Books.RemoveAll(leaving.Contains);
        _main.Controller.UnloadIfRemoved();
        await _main.RescanAsync();
    }
    [RelayCommand] private async Task Rescan() => await _main.RescanAsync();

    [RelayCommand]
    private void BackUp()
    {
        var file = _main.Shell.PickSaveFile("Save a backup", "Zip archive|*.zip", "Audlet-backup-" + DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ".zip");
        if (file is null) return;
        _main.Store.SaveNow();
        try { Backup.Create(AppPaths.Root, file); _main.ShowToast("Backup saved"); }
        catch (Exception ex) { ErrorLog.Write(AppPaths.Root, "backup", ex); _main.ShowToast("Could not save the backup: " + ex.Message); }
    }

    [RelayCommand]
    private void Restore()
    {
        var file = _main.Shell.PickFile("Restore a backup", "Zip archive|*.zip");
        if (file is null) return;
        if (!_main.Shell.Confirm("Replace your library, settings and statistics with this backup? Audlet will restart.", "Restore")) return;
        try
        {
            Backup.Restore(AppPaths.Root, file);
            _main.Store.Load();
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true });
            _main.Shell.Shutdown();
        }
        catch (Exception ex) { ErrorLog.Write(AppPaths.Root, "restore", ex); _main.ShowToast("Could not restore: " + ex.Message); }
    }

    [RelayCommand] private void OpenDataFolder() => Process.Start("explorer.exe", AppPaths.Root);

    [RelayCommand]
    private void ChooseBackupFolder()
    {
        var folder = _main.Shell.PickFolder("Choose a second folder for daily backups");
        if (folder is null) return;
        S.BackupFolder = folder;
        OnPropertyChanged(nameof(BackupFolderLabel));
        _main.Store.SaveNow();
        try { Backup.Daily(AppPaths.Root, DateTime.Today, S.BackupFolder); _main.ShowToast("Backup written to " + Path.GetFileName(S.BackupFolder)); }
        catch (Exception ex) { ErrorLog.Write(AppPaths.Root, "backup", ex); _main.ShowToast("Could not write there: " + ex.Message); }
    }

    [RelayCommand] private void ClearBackupFolder() { S.BackupFolder = null; OnPropertyChanged(nameof(BackupFolderLabel)); Apply(); }
}

public sealed partial class KeyRow(string action, string label, bool global = false) : ObservableObject
{
    public string Action { get; } = action;
    public string Label { get; } = label;
    public bool Global { get; } = global;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Display))] private string _gesture = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Display))] private bool _capturing;
    public string Display => Capturing ? "Press a key..." : Gesture == "" ? "Not set" : Gesture;
}
