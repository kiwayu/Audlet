using System.Windows;
using System.Windows.Controls;

namespace Audlet.Views;

// Now Playing's cover over its title, author, subtitle and blurb, one under another. The text keeps its height and the
// cover, the first child, shrinks into what is left, but not below 120 px: from there the blurb, the last child, gives
// up whole lines instead.
public sealed class CoverColumn : Panel
{
    private const double MinCover = 120;

    protected override Size MeasureOverride(Size available)
    {
        var kids = InternalChildren;
        var blurb = (TextBlock)kids[kids.Count - 1];
        double text = 0, width = 0;
        for (var i = 1; i < kids.Count; i++) { kids[i].Measure(new Size(available.Width, double.PositiveInfinity)); text += kids[i].DesiredSize.Height; }
        var lacking = MinCover - (available.Height - text);
        if (lacking > 0)
        {
            var keep = blurb.DesiredSize.Height - lacking;
            var oneLine = blurb.FontFamily.LineSpacing * blurb.FontSize + blurb.Margin.Top + blurb.Margin.Bottom;
            text -= blurb.DesiredSize.Height;
            blurb.Measure(new Size(available.Width, keep >= oneLine ? keep : 0));   // measured shorter, it keeps the whole lines that fit
            text += blurb.DesiredSize.Height;
        }
        kids[0].Measure(new Size(available.Width, Math.Max(MinCover, available.Height - text)));
        foreach (UIElement kid in kids) width = Math.Max(width, kid.DesiredSize.Width);
        // Shortcut: when the cover is short of 120 px even without the blurb, the text runs into the margin below instead of being cut; fine while that margin is 24 px
        return new Size(width, Math.Min(available.Height, kids[0].DesiredSize.Height + text));
    }

    protected override Size ArrangeOverride(Size final)
    {
        double y = 0;
        foreach (UIElement kid in InternalChildren) { kid.Arrange(new Rect(0, y, final.Width, kid.DesiredSize.Height)); y += kid.DesiredSize.Height; }
        return final;
    }
}
