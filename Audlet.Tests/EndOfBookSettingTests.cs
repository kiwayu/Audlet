using System.Windows.Automation;
using System.Windows.Controls;
using Audlet.Models;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// What follows the end of a book reads in words in Settings, as the library's sort and grouping do, not as code names.
public class EndOfBookSettingTests
{
    [Fact]
    public void TheEndOfBookChoicesReadInWords() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var vm = new SettingsViewModel(app.Main);
        var view = new SettingsView { DataContext = vm };
        AppThread.Layout(view, 900, 2400);
        var box = AppThread.Descendants(view).OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "At the end of a book");

        var shown = new List<string>();
        foreach (var action in Enum.GetValues<EndOfBookAction>())
        {
            vm.EndOfBook = action;
            box.GetBindingExpression(System.Windows.Controls.Primitives.Selector.SelectedItemProperty)!.UpdateTarget();
            AppThread.Layout(view, 900, 2400);
            shown.Add(AppThread.Descendants(box).OfType<TextBlock>().Single().Text);
        }

        Assert.Equal(["Stop", "Open the next book", "Play the next book"], shown);
        return Task.CompletedTask;
    });
}
