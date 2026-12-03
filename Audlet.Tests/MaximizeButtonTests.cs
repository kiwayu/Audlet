using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Audlet.Views;

namespace Audlet.Tests;

public class MaximizeButtonTests
{
    [Fact]
    public void TheMaximizeButtonSaysRestoreWhileTheWindowIsMaximized() => RescanTests.OnUiThread(() =>
    {
        var glass = (ResourceDictionary)Application.LoadComponent(new Uri("/Audlet;component/Views/Glass.xaml", UriKind.Relative));
        var button = new Button { Style = (Style)glass["CaptionButton"], Resources = { MergedDictionaries = { glass } } };

        MainWindow.ShowState(button, WindowState.Maximized);
        Assert.Equal(("\uE923", "Restore", "Restore"), (button.Content as string, button.ToolTip as string, AutomationProperties.GetName(button)));

        MainWindow.ShowState(button, WindowState.Normal);
        Assert.Equal(("\uE922", "Maximize", "Maximize"), (button.Content as string, button.ToolTip as string, AutomationProperties.GetName(button)));
        return Task.CompletedTask;
    });
}
