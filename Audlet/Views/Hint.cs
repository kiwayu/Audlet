using System.Windows;

namespace Audlet.Views;

// A grey hint inside an empty text box, or a combo box with nothing chosen, drawn by their templates in Controls.xaml.
public static class Hint
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached("Text", typeof(string), typeof(Hint));
    public static string? GetText(DependencyObject d) => (string?)d.GetValue(TextProperty);
    public static void SetText(DependencyObject d, string? value) => d.SetValue(TextProperty, value);
}
