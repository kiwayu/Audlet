using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Xml;
using System.Xml.Linq;
using Audlet.ViewModels;

namespace Audlet.Tests;

// WPF names a control by AutomationProperties.Name or its own text, without ContentStringFormat or icon glyphs; a tooltip or bound LabeledBy gives none.
public class ScreenReaderNameTests
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly string[] Controls = ["Button", "RepeatButton", "ToggleButton", "CheckBox", "RadioButton", "MenuItem", "ListBoxItem", "Slider", "ComboBox", "TextBox", "PasswordBox", "GridSplitter"];
    private static readonly string[] Inputs = ["Slider", "ComboBox", "TextBox", "PasswordBox", "GridSplitter"];   // their text is a value, not a name
    private const string NameFromToolTip = "{Binding ToolTip, RelativeSource={RelativeSource Self}}";

    internal static string AppFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir.FullName, "Audlet.sln"))) dir = dir.Parent!;
        return Path.Combine(dir.FullName, "Audlet");
    }

    [Fact]
    public void EveryControlAndListItemHasTextOrAName()
    {
        var app = AppFolder();
        var glass = XDocument.Load(Path.Combine(app, "Views", "Glass.xaml"));
        var files = Directory.GetFiles(app, "*.xaml", SearchOption.AllDirectories).Where(f => !f.Contains(@"\obj\") && !f.Contains(@"\bin\")).ToList();
        var missing = new List<string>();
        var checkedCount = 0;
        foreach (var file in files)
        {
            var doc = XDocument.Load(file, LoadOptions.SetLineInfo);
            var styles = doc.Descendants(Wpf + "Style").Concat(glass.Descendants(Wpf + "Style"))
                .Where(s => s.Attribute(X + "Key") is not null).GroupBy(s => s.Attribute(X + "Key")!.Value).ToDictionary(g => g.Key, g => g.First());
            string Where(XElement e) => $"{Path.GetFileName(file)}:{((IXmlLineInfo)e).LineNumber} {e.Name.LocalName}";

            foreach (var e in doc.Descendants().Where(e => e.Name.Namespace == Wpf && Controls.Contains(e.Name.LocalName) && !e.Ancestors(Wpf + "ControlTemplate").Any()))
            {
                checkedCount++;
                if (!Named(e, styles) && (Inputs.Contains(e.Name.LocalName) || !HasText(e, doc))) missing.Add(Where(e));
            }

            // An item shown through a template or one of its properties is otherwise announced by its type name or code name.
            foreach (var list in doc.Descendants().Where(e => e.Name == Wpf + "ItemsControl" || e.Name == Wpf + "ListBox" || e.Name == Wpf + "ComboBox"))
            {
                var template = list.Element(Wpf + (list.Name.LocalName + ".ItemTemplate"))?.Elements().First();
                if (template is null && list.Attribute("DisplayMemberPath") is null) continue;
                checkedCount++;
                // An item that is one control is announced by that control, checked above.
                if (template is not null && Controls.Contains(template.Elements().First(c => !c.Name.LocalName.Contains('.')).Name.LocalName)) continue;
                var itemName = list.Element(Wpf + (list.Name.LocalName + ".ItemContainerStyle"))?.Descendants(Wpf + "Setter")
                    .Any(s => (string?)s.Attribute("Property") == "AutomationProperties.Name") == true;
                if (!itemName) missing.Add(Where(list) + " items");
            }
        }
        Assert.True(checkedCount > 100, $"only {checkedCount} controls found under {app}");
        Assert.True(missing.Count == 0, $"{missing.Count} of {checkedCount} have neither text nor a name:\n" + string.Join("\n", missing));
    }

    [Fact]
    public void TheChapterMarksOnTheSeekBarShowNothingToAScreenReader() => RescanTests.OnUiThread(() =>
    {
        var marks = XDocument.Load(Path.Combine(AppFolder(), "Views", "NowPlayingView.xaml")).Descendants().Single(e => (string?)e.Attribute(X + "Name") == "TickHost");
        var type = marks.Name.Namespace == Wpf ? typeof(ItemsControl).Assembly.GetType("System.Windows.Controls." + marks.Name.LocalName, throwOnError: true)!
            : typeof(Audlet.Converters.PlayGlyph).Assembly.GetType(Regex.Match(marks.Name.NamespaceName, "^clr-namespace:([^;]+)").Groups[1].Value + "." + marks.Name.LocalName, throwOnError: true)!;
        var list = (ItemsControl)Activator.CreateInstance(type)!;
        list.ItemsSource = new[] { new TickMark(0.25, "Two", 2), new TickMark(0.5, "Three", 4) };
        var view = new UserControl { Content = list };
        view.Measure(new Size(200, 6));
        view.Arrange(new Rect(0, 0, 200, 6));

        // Screen readers walk the control and content views; the raw view may keep an empty node, as AccessibilityView Raw does in UWP.
        Assert.DoesNotContain(UIElementAutomationPeer.CreatePeerForElement(view).GetChildren() ?? [], p => p.IsControlElement() || p.IsContentElement() || p.GetChildren() is { Count: > 0 });
        return Task.CompletedTask;
    });

    private static bool Named(XElement e, Dictionary<string, XElement> styles)
    {
        if (e.Attribute("AutomationProperties.Name") is not null || e.Element(Wpf + "AutomationProperties.Name") is not null) return true;
        for (var key = StaticKey((string?)e.Attribute("Style")); key is not null && styles.TryGetValue(key, out var style); key = StaticKey((string?)style.Attribute("BasedOn")))
        {
            var setter = style.Elements(Wpf + "Setter").FirstOrDefault(s => (string?)s.Attribute("Property") == "AutomationProperties.Name");
            if (setter is not null) return (string?)setter.Attribute("Value") != NameFromToolTip || e.Attribute("ToolTip") is not null;
        }
        return false;
    }

    private static string? StaticKey(string? markup) => markup is null ? null : Regex.Match(markup, @"^\{StaticResource (\w+)\}$") is { Success: true } m ? m.Groups[1].Value : null;

    private static bool HasText(XElement e, XDocument doc) =>
        new[] { "Content", "Header" }.Any(a => e.Attribute(a) is { } v && Readable(v.Value, doc, formatted: a == "Content" && e.Attribute("ContentStringFormat") is not null))
        || e.Descendants().Any(d => d.Attribute("Text") is { } t && Readable(t.Value, doc, formatted: false))
        || e.DescendantNodes().OfType<XText>().Any(t => t.Value.Any(char.IsLetter));

    private static bool Readable(string value, XDocument doc, bool formatted)
    {
        if (!value.StartsWith('{')) return value.Any(char.IsLetter);
        if (!value.StartsWith("{Binding") || formatted) return false;
        var converter = Regex.Match(value, @"Converter=\{StaticResource (\w+)\}");
        return !converter.Success || ConverterGivesWords(doc, converter.Groups[1].Value);
    }

    // The converters here turn a flag into what the control shows, so both answers must be words.
    private static bool ConverterGivesWords(XDocument doc, string key)
    {
        var declared = doc.Descendants().First(d => (string?)d.Attribute(X + "Key") == key);
        var ns = Regex.Match(declared.Name.NamespaceName, "^clr-namespace:([^;]+)").Groups[1].Value;
        var type = typeof(Audlet.Converters.PlayGlyph).Assembly.GetType(ns + "." + declared.Name.LocalName, throwOnError: true)!;
        var converter = (IValueConverter)Activator.CreateInstance(type)!;
        return new object[] { true, false }.All(v => converter.Convert(v, typeof(string), null!, CultureInfo.InvariantCulture) is string s && s.Any(char.IsLetter));
    }
}
