using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Audlet.Models;
using Audlet.ViewModels;

namespace Audlet.Views;

public partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    private static KeyRow Row(object sender) => (KeyRow)((Button)sender).DataContext;

    private void KeyButton_Click(object sender, RoutedEventArgs e) { Row(sender).Capturing = true; ((Button)sender).Focus(); }

    private void KeyButton_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Record(Row(sender), e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers, (SettingsViewModel)DataContext)) e.Handled = true;
    }

    // Whether the shortcut being recorded took the key press; static so a test needs no view.
    public static bool Record(KeyRow row, Key key, ModifierKeys mods, SettingsViewModel vm)
    {
        // Tab still moves focus on, which ends the recording, so the keyboard can always leave the button.
        if (!row.Capturing || Keybindings.MovesFocus(KeyGestures.Format(key, mods))) return false;
        if (KeyGestures.IsModifier(key)) return true;
        row.Capturing = false;
        if (key != Key.Escape) vm.SetKey(row, KeyGestures.Format(key, mods));
        return true;
    }

    private void KeyButton_LostFocus(object sender, KeyboardFocusChangedEventArgs e) => Row(sender).Capturing = false;
}
