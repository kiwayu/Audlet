using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Audlet.Converters;
using Audlet.Models;
using Audlet.ViewModels;

namespace Audlet.Views;

public partial class LibraryView : UserControl
{
    public LibraryView() => InitializeComponent();

    private void Cards_Upcoming(IReadOnlyList<object> items) => CoverImage.Prefetch(items.OfType<Book>().Select(b => b.CoverPath));

    private void Card_Click(object sender, MouseButtonEventArgs e) => Open(sender);
    private void Card_Invoked(object sender, RoutedEventArgs e) => Open(sender);

    private void Card_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Space) || !ListEntry.ActsOn(e.Key, Keyboard.Modifiers, e.IsRepeat)) return;
        Open(sender);
        e.Handled = true;
    }

    private void Open(object card)
    {
        if (card is Border { DataContext: Book book } && DataContext is LibraryViewModel vm) vm.OpenCommand.Execute(book);
    }
}
