using System.Drawing;

namespace Audlet.Views;

// A screen as Windows reports it, in device pixels: the part the taskbar leaves free, and its scale (1.5 at 150%).
public sealed record Display(Rectangle WorkArea, double Scale);

public static class MiniPlayerPlace
{
    public const int Margin = 24;   // from the corner of the screen it first shows in, as the gutter around every page

    // Where the mini player goes, in device pixels, for a window of the given size in device-independent pixels. Its saved
    // top-left stays on the screen that holds it, or comes onto the nearest screen when that point is on none (a monitor
    // unplugged, the resolution lowered); never placed, it takes the bottom-right corner of the screen that holds home. It
    // takes the scale of that screen and moves in until all of it shows, or its top-left when the screen is smaller.
    public static Rectangle Fit(Point? saved, Point home, Size dips, IReadOnlyList<Display> screens)
    {
        var screen = screens.MinBy(s => Distance(saved ?? home, s.WorkArea))!;
        var (work, scale) = (screen.WorkArea, screen.Scale);
        var size = new Size((int)Math.Round(dips.Width * scale), (int)Math.Round(dips.Height * scale));
        var margin = (int)Math.Round(Margin * scale);
        var at = saved ?? new Point(work.Right - margin - size.Width, work.Bottom - margin - size.Height);
        return new Rectangle(Math.Max(work.Left, Math.Min(at.X, work.Right - size.Width)), Math.Max(work.Top, Math.Min(at.Y, work.Bottom - size.Height)), size.Width, size.Height);
    }

    // Squared, and none for a point inside.
    private static long Distance(Point p, Rectangle r)
    {
        long dx = Math.Max(0, Math.Max(r.Left - p.X, p.X - (r.Right - 1))), dy = Math.Max(0, Math.Max(r.Top - p.Y, p.Y - (r.Bottom - 1)));
        return dx * dx + dy * dy;
    }
}
