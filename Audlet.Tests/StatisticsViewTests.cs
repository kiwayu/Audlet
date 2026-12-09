using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Audlet.Models;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// What the Statistics page says in words: its panels' headings, the months as a person writes them, the top author.
public class StatisticsViewTests
{
    private static void InCulture(string name, Action action)
    {
        var old = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(name);
        try { action(); } finally { CultureInfo.CurrentCulture = old; }
    }

    // Each panel has a heading on one line with the other's, and a month reads as it is written where the listener lives.
    [Fact]
    public void BothPanelsHaveAHeadingAndMonthsReadAsWritten() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        app.Store.Stats.Months.AddRange([new MonthStats { Month = "2020-01", ListenedSec = 3600 }, new MonthStats { Month = "2020-02", ListenedSec = 60 }]);
        app.Store.Library.Books.Add(new Book { Id = app.Folder("Dune"), Title = "Dune", ListenedSec = 3660 });
        InCulture("en-GB", () =>
        {
            var vm = new StatisticsViewModel(app.Main);
            Assert.Equal(["Feb 2020", "Jan 2020"], vm.Months.Select(m => m.Month));
            var view = new StatisticsView { DataContext = vm };
            AppThread.Layout(view, 1100, 700);

            TextBlock Text(string text) => AppThread.Descendants(view).OfType<TextBlock>().Single(t => t.Text == text);
            var (days, books) = (Text("Last 14 days"), Text("Books"));
            Assert.Equal(days.TranslatePoint(default, view).Y, books.TranslatePoint(default, view).Y);
            Assert.Equal((days.FontWeight, days.FontSize), (books.FontWeight, books.FontSize));
            Assert.True(books.TranslatePoint(default, view).Y < Text("Dune").TranslatePoint(default, view).Y);
        });
        InCulture("fr-FR", () => Assert.Equal("janv. 2020", new StatisticsViewModel(app.Main).Months[^1].Month));
        return Task.CompletedTask;
    });

    // Listening with no author in the tags of any book listened to has no most listened author to name; that is not "nobody yet".
    [Fact]
    public void TheTopAuthorTileSaysUnknownWhenTheBooksListenedToNameNoAuthor() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        Assert.Equal("nobody yet", new StatisticsViewModel(app.Main).TopAuthor);

        app.Store.Stats.Months.Add(new MonthStats { Month = "2026-12", ListenedSec = 600 });
        app.Store.Library.Books.Add(new Book { Id = app.Folder("Untagged"), Title = "Untagged", ListenedSec = 600 });
        Assert.Equal("unknown", new StatisticsViewModel(app.Main).TopAuthor);

        app.Store.Library.Books.Add(new Book { Id = app.Folder("Emma"), Title = "Emma", Author = "Jane Austen", ListenedSec = 60 });
        Assert.Equal("Jane Austen", new StatisticsViewModel(app.Main).TopAuthor);
        return Task.CompletedTask;
    });
}
