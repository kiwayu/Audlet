using System.Xml.Linq;

namespace Audlet.Tests;

public class SettingsCreditTests
{
    [Fact]
    public void SettingsEndsWithTheLibraryCreditInSecondaryText()
    {
        XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var settings = XDocument.Load(Path.Combine(ScreenReaderNameTests.AppFolder(), "Views", "SettingsView.xaml"));

        var foot = settings.Root!.Element(wpf + "ScrollViewer")!.Element(wpf + "StackPanel")!.Elements().Last();

        Assert.Equal(wpf + "TextBlock", foot.Name);
        Assert.Equal("Audio by BASS and BASS_FX from Un4seen Developments. Speed by SoundTouch. Tags by Audio Tools Library.", (string?)foot.Attribute("Text"));
        Assert.Equal("{DynamicResource GlassMutedBrush}", (string?)foot.Attribute("Foreground"));
    }
}
