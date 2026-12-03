using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Audlet.ViewModels;

namespace Audlet.Views;

public partial class BookmarksView : UserControl
{
    public BookmarksView()
    {
        InitializeComponent();
        // Delete on the last bookmark leaves the page empty; focus goes back to its entry in the sidebar.
        Loaded += (_, _) => RowList.Owner = (Window.GetWindow(this) as MainWindow)?.Nav.SelectedItem as UIElement;
    }

    private void Row_Click(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not Button) Open(sender);
    }

    private void Row_Invoked(object sender, RoutedEventArgs e) => Open(sender);

    private void Row_KeyDown(object sender, KeyEventArgs e)
    {
        if (!ListEntry.ActsOn(e.Key, Keyboard.Modifiers, e.IsRepeat)) return;
        if (e.Key == Key.Enter) Open(sender);
        else if (e.Key == Key.Delete && sender is Border { DataContext: BookmarkRow r } && DataContext is BookmarksViewModel vm) vm.DeleteCommand.Execute(r);   // as its ✕ does
        else return;
        e.Handled = true;
    }

    private void Open(object row)
    {
        if (row is Border { DataContext: BookmarkRow r } && DataContext is BookmarksViewModel vm) vm.OpenCommand.Execute(r);
    }
}
