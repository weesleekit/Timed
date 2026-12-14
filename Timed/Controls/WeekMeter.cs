using System.Drawing.Drawing2D;
using Timed.Core.Hours;

namespace Timed.Controls;

/// <summary>Progress through the contracted hours, with a marker for where the pattern says it should be by now.</summary>
internal class WeekMeter : Control
{
    private WeekSummary? week;

    public WeekMeter()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.ProgressBar;
    }

    public void SetData(WeekSummary newWeek)
    {
        week = newWeek;
        AccessibleName = $"{week.Worked.Short()} of {week.Target.Short()}";
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (week == null || week.Target <= TimeSpan.Zero)
        {
            return;
        }
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int barHeight = LogicalToDeviceUnits(12);
        var track = new RectangleF(1, (Height - barHeight) / 2f, Width - 3, barHeight);

        // Past 100% the whole bar is the hours done, and the contract becomes a point along it.
        double scale = Math.Max(week.Worked / week.Target, 1);
        Fill(g, track, Theme.AccentTrack);
        if (week.Worked > TimeSpan.Zero)
        {
            Fill(g, track with { Width = Math.Max(barHeight, (float)(track.Width * (week.Worked / week.Target) / scale)) }, Theme.Accent);
        }

        if (week.PlannedRemaining > TimeSpan.Zero && week.PlannedByNow > TimeSpan.Zero && week.PlannedByNow < week.Target)
        {
            Mark(g, track, week.PlannedByNow / week.Target / scale);
        }
        if (scale > 1.005)
        {
            Mark(g, track, 1 / scale);
        }
    }

    private void Mark(Graphics g, RectangleF track, double fraction)
    {
        float x = track.Left + (float)(track.Width * fraction);
        using var pen = new Pen(Theme.Ink, LogicalToDeviceUnits(2));
        g.DrawLine(pen, x, 1, x, Height - 2);
    }

    private static void Fill(Graphics g, RectangleF r, Color colour)
    {
        using var brush = new SolidBrush(colour);
        using var path = new GraphicsPath();
        float d = Math.Min(r.Height, r.Width);
        path.AddArc(r.Left, r.Top, d, r.Height, 90, 180);
        path.AddArc(r.Right - d, r.Top, d, r.Height, 270, 180);
        path.CloseFigure();
        g.FillPath(brush, path);
    }
}
