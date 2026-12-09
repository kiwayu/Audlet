using System.Windows;

namespace Audlet.Views;

public partial class InputDialog : Window
{
    public InputDialog() => InitializeComponent();

    // Returns the trimmed text, or null when cancelled or empty.
    public static string? Ask(string title, string prompt, string initial = "")
    {
        var dlg = new InputDialog { Title = title, Owner = Application.Current.MainWindow };
        dlg.Prompt.Text = prompt;
        dlg.Input.Text = initial;
        dlg.Input.SelectAll();
        dlg.Input.Focus();
        // The chrome makes the whole window its content, so it takes the content's size; SizeToContent would add the title bar
        // the chrome takes away, and leave that strip unpainted.
        var content = (UIElement)dlg.Content;
        content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        (dlg.Width, dlg.Height) = (content.DesiredSize.Width, content.DesiredSize.Height);
        return dlg.ShowDialog() == true && dlg.Input.Text.Trim() is { Length: > 0 } text ? text : null;
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
