using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Audlet.ViewModels;

namespace Audlet.Views;

public partial class BookmarksView : UserControl
{
    public BookmarksView() => InitializeComponent();

    private void Row_Click(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not Button) Open(sender);
    }

    private void Row_Invoked(object sender, RoutedEventArgs e) => Open(sender);

    private void Row_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        Open(sender);
        e.Handled = true;
    }

    private void Open(object row)
    {
        if (row is Border { DataContext: BookmarkRow r } && DataContext is BookmarksViewModel vm) vm.OpenCommand.Execute(r);
    }
}
