using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Xml;
using System.Xml.Linq;
using Audlet.Models;
using Audlet.Tests.E2E;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// WPF names a control by AutomationProperties.Name or its own text, without ContentStringFormat or icon glyphs; a tooltip or bound LabeledBy gives none.
public class ScreenReaderNameTests
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly string[] Controls = ["Button", "RepeatButton", "ToggleButton", "CheckBox", "RadioButton", "MenuItem", "ListBoxItem", "Slider", "ComboBox", "TextBox", "PasswordBox", "GridSplitter", "ListEntry"];
    // Their text is a value, not a name; a card or row would read out each of its lines.
    private static readonly string[] Inputs = ["Slider", "ComboBox", "TextBox", "PasswordBox", "GridSplitter", "ListEntry"];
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

            foreach (var e in doc.Descendants().Where(e => (e.Name.Namespace == Wpf || e.Name.LocalName == "ListEntry") && Controls.Contains(e.Name.LocalName) && !e.Ancestors(Wpf + "ControlTemplate").Any()))
            {
                checkedCount++;
                if (!Named(e, styles) && (Inputs.Contains(e.Name.LocalName) || !HasText(e, doc))) missing.Add(Where(e));
            }

            // An item shown through a template or one of its properties is otherwise announced by its type name or code name.
            foreach (var list in doc.Descendants().Where(e => e.Name == Wpf + "ItemsControl" || e.Name == Wpf + "ListBox" || e.Name == Wpf + "ComboBox" || e.Name.LocalName == "ItemList"))
            {
                var template = list.Elements().FirstOrDefault(p => p.Name.LocalName.EndsWith(".ItemTemplate"))?.Elements().First();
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

    // The card or row the keyboard focuses is what a screen reader reads out: a list item of a list, named as it shows,
    // that Invoke acts on as Enter does. Invoke returns before the card or row acts, as a button's does, so a screen
    // reader is not held up while a book loads; the view acts once the work queued behind it runs.
    [Fact]
    public void ALibraryCardIsAListItemNamedByItsBookThatInvokeOpens() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var dune = new Book { Id = app.Folder("Dune"), Title = "Dune", Author = "Frank Herbert", State = BookState.Started, Files = [new AudioFile(app.Folder("Dune.wav"), 100, "01")], PositionSec = 50 };
        var piranesi = new Book { Id = app.Folder("Piranesi"), Title = "Piranesi" };
        var lost = new Book { Id = app.Folder("Lost"), Title = "Lost", Author = "Ann Leckie", Missing = true };
        app.Store.Library.Books.AddRange([dune, piranesi, lost]);
        var view = new LibraryView { DataContext = new LibraryViewModel(app.Main, Section.Library) };
        AppThread.Layout(view, 1100, 700);

        var card = Entry(view, dune);
        Assert.Equal((AutomationControlType.ListItem, "Dune, Frank Herbert, Started 50%"), (card.GetAutomationControlType(), card.GetName()));
        Assert.Equal("Piranesi, New", Entry(view, piranesi).GetName());
        Assert.Equal("Lost, Ann Leckie, New, missing", Entry(view, lost).GetName());   // the card shows it faded
        AssertInAList(view, card);

        ((IInvokeProvider)card.GetPattern(PatternInterface.Invoke)).Invoke();
        Assert.Equal(Section.Library, app.Main.Section);
        AppThread.Layout(view, 1100, 700);
        Assert.Equal((Section.NowPlaying, dune), (app.Main.Section, app.Main.Controller.CurrentBook));
        return Task.CompletedTask;
    });

    [Fact]
    public void ChaptersBookmarksAndHistoryRowsAreListItemsNamedAsTheyShowThatInvokeJumpsTo() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var file = app.Folder("Now.wav");
        AppSession.WriteTone(file, 8, 440);
        var mark = new Bookmark(0, 5, "Rocky", DateTime.UnixEpoch);
        var back = new HistoryEntry(HistoryKind.Seek, 0, 3, DateTime.UnixEpoch);
        var book = new Book { Id = app.Folder("Now"), Title = "Now", Files = [new AudioFile(file, 8, "01")], Chapters = [new("One", 0, 0, 2), new("Two", 0, 2, 8)], Bookmarks = [mark], History = [back] };
        app.Store.Library.Books.Add(book);
        app.Main.Controller.LoadBook(book, play: false);
        var vm = new NowPlayingViewModel(app.Main);
        var view = new NowPlayingView { DataContext = vm };
        AppThread.Layout(view, 1100, 720);

        var two = Entry(view, vm.Chapters[1]);
        Assert.Equal((AutomationControlType.ListItem, "Two 0:06"), (two.GetAutomationControlType(), two.GetName()));
        AssertInAList(view, two);
        ((IInvokeProvider)two.GetPattern(PatternInterface.Invoke)).Invoke();
        Assert.Equal(0, app.Main.Controller.PositionSec, 1);
        AppThread.Layout(view, 1100, 720);
        Assert.Equal(2, app.Main.Controller.PositionSec, 1);

        Tab(view, "Bookmarks");
        var row = Entry(view, vm.Bookmarks.Single(r => r.Bookmark == mark));
        Assert.Equal((AutomationControlType.ListItem, "Rocky 0:05"), (row.GetAutomationControlType(), row.GetName()));
        AssertInAList(view, row);
        ((IInvokeProvider)row.GetPattern(PatternInterface.Invoke)).Invoke();
        Assert.Equal(2, app.Main.Controller.PositionSec, 1);
        AppThread.Layout(view, 1100, 720);
        Assert.Equal(5, app.Main.Controller.PositionSec, 1);

        Tab(view, "History");
        var entry = Entry(view, back);
        Assert.Equal((AutomationControlType.ListItem, "Seek - 0:03"), (entry.GetAutomationControlType(), entry.GetName()));
        AssertInAList(view, entry);
        ((IInvokeProvider)entry.GetPattern(PatternInterface.Invoke)).Invoke();
        Assert.Equal(5, app.Main.Controller.PositionSec, 1);
        AppThread.Layout(view, 1100, 720);
        Assert.Equal(3, app.Main.Controller.PositionSec, 1);
        return Task.CompletedTask;
    });

    [Fact]
    public void ABookmarksPageRowIsAListItemNamedByItsBookmarkThatInvokeOpens() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var mark = new Bookmark(0, 5, "Rocky", DateTime.UnixEpoch);
        var book = new Book { Id = app.Folder("Now"), Title = "Now", Files = [new AudioFile(app.Folder("Now.wav"), 8, "01")], Bookmarks = [mark] };
        app.Store.Library.Books.Add(book);
        var vm = new BookmarksViewModel(app.Main);
        var view = new BookmarksView { DataContext = vm };
        AppThread.Layout(view, 1100, 700);

        var row = Entry(view, vm.Rows.Single());
        Assert.Equal((AutomationControlType.ListItem, "Now - 0:05 Rocky"), (row.GetAutomationControlType(), row.GetName()));
        AssertInAList(view, row);
        ((IInvokeProvider)row.GetPattern(PatternInterface.Invoke)).Invoke();
        Assert.Equal(Section.Library, app.Main.Section);
        AppThread.Layout(view, 1100, 700);
        Assert.Equal((Section.NowPlaying, book), (app.Main.Section, app.Main.Controller.CurrentBook));
        return Task.CompletedTask;
    });

    // The speed presets are one choice: the speed that plays reads above the slider and its preset shows selected, to the
    // eye and to a screen reader. Enter on a preset picks it, as a click does.
    [Fact]
    public void TheSpeedThatPlaysReadsAboveTheSliderAndItsPresetIsSelected() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var view = new NowPlayingView { DataContext = new NowPlayingViewModel(app.Main) };
        AppThread.Layout(view, 1100, 720);
        var popup = (FrameworkElement)((Popup)view.FindName("SpeedPopup")).Child;
        AppThread.Layout(popup, 300, 400);
        RadioButton Preset(string name) => AppThread.Descendants(popup).OfType<RadioButton>().Single(r => AutomationProperties.GetName(r) == name);
        string[] Selected() => AppThread.Descendants(popup).OfType<RadioButton>()
            .Where(r => ((ISelectionItemProvider)UIElementAutomationPeer.CreatePeerForElement(r).GetPattern(PatternInterface.SelectionItem)).IsSelected)
            .Select(AutomationProperties.GetName).ToArray();
        bool Reads(string text) => AppThread.Descendants(popup).OfType<TextBlock>().Any(t => t.Text == text);

        Assert.Equal(["1.00x"], Selected());
        Assert.True(Reads("Speed 1.00x"));
        Assert.True(Reads("0.75x") && Reads("3.00x"));   // the presets show as they are named
        app.Main.Controller.SetSpeed(1.5);
        Assert.Equal(["1.50x"], Selected());
        app.Main.Controller.SetSpeed(1.1);   // from the slider: no preset
        Assert.Empty(Selected());
        Assert.True(Reads("Speed 1.10x"));

        ShortcutKeysTests.Press(Preset("2.00x"), Key.Enter);
        Assert.Equal(2.0, app.Main.Controller.Speed);
        Assert.Equal(["2.00x"], Selected());
        return Task.CompletedTask;
    });

    // Chooses a tab on Now Playing, as a click does, and lays out the pane it shows.
    internal static void Tab(FrameworkElement view, string name)
    {
        AppThread.Descendants(view).OfType<RadioButton>().Single(r => (string)r.Content == name).IsChecked = true;
        AppThread.Layout(view, view.ActualWidth, view.ActualHeight);
    }

    // The peer of the element that takes keyboard focus for this item: what a screen reader is told has focus.
    private static AutomationPeer Entry(FrameworkElement view, object item) =>
        UIElementAutomationPeer.CreatePeerForElement(AppThread.Descendants(view).OfType<FrameworkElement>().Single(e => e.Focusable && e is not ButtonBase && Equals(e.DataContext, item)));

    private static void AssertInAList(FrameworkElement view, AutomationPeer item)
    {
        static IEnumerable<AutomationPeer> All(AutomationPeer p) => (p.GetChildren() ?? []).SelectMany(c => All(c).Prepend(c));
        Assert.Contains(All(UIElementAutomationPeer.CreatePeerForElement(view)), p => p.GetAutomationControlType() == AutomationControlType.List && (p.GetChildren() ?? []).Contains(item));
    }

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
