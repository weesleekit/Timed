using System.ComponentModel;
using System.Drawing.Drawing2D;
using Timed.Core.Data;
using Timed.Core.Hours;

namespace Timed.Controls;

internal record TimeRange(DateTime StartUtc, DateTime EndUtc);

/// <summary>
/// A week as seven rows, each running from 5am to 5am. Blocks are drawn at the local time where they were recorded,
/// one stripe per project. The working pattern is shaded behind them.
/// </summary>
internal class TimelineControl : Control
{
    private const int SnapMinutes = 5;

    private readonly ToolTip tip = new() { InitialDelay = 300, ReshowDelay = 100, AutoPopDelay = 20000 };
    private readonly HashSet<int> selected = [];
    private List<Block> blocks = [];
    private WeekSummary? week;
    private DateTime nowUtc;
    private TimeZoneInfo zone = TimeZoneInfo.Local;
    private string tipText = "";
    private (int Day, double From, double To)? drag;

    public event Action? SelectionChanged;
    public event Action<Block>? BlockOpened;
    public event Action<TimeRange>? RangeDrawn;
    public event Action<Point>? BlockMenuWanted;
    public event Action<DaySummary, Point>? DayMenuWanted;

    public TimelineControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleName = "Week timeline";
        AccessibleRole = AccessibleRole.Chart;
    }

    [Browsable(false)]
    public IReadOnlyList<Block> Selection => blocks.FindAll(b => selected.Contains(b.Id));

    /// <summary>The selected day, or null for the whole week.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DateOnly? SelectedDay { get; private set; }

    public void SetData(WeekSummary newWeek, List<Block> newBlocks, DateTime now, TimeZoneInfo currentZone)
    {
        if (week?.Monday != newWeek.Monday)
        {
            SelectedDay = null;
        }
        (week, blocks, nowUtc, zone) = (newWeek, newBlocks, now, currentZone);
        selected.IntersectWith(blocks.Select(b => b.Id));
        Invalidate();
    }

    public void Select(int? blockId)
    {
        selected.Clear();
        if (blockId is { } id)
        {
            selected.Add(id);
        }
        Invalidate();
        SelectionChanged?.Invoke();
    }

    // Layout

    private int Px(int logical) => LogicalToDeviceUnits(logical);
    private int PlotLeft => Px(92);
    private int PlotRight => Width - Px(112);
    private int PlotTop => Px(26);
    private float RowHeight => (Height - PlotTop - 1) / 7f;
    private float X(double hoursFrom5) => PlotLeft + (float)(hoursFrom5 / 24 * (PlotRight - PlotLeft));
    private double HoursAt(int x) => Math.Clamp((x - PlotLeft) * 24.0 / (PlotRight - PlotLeft), 0, 24);
    private RectangleF Row(int day) => new(0, PlotTop + day * RowHeight, Width, RowHeight);

    private RectangleF Bar(int day, double from, double to)
    {
        RectangleF row = Row(day);
        float inset = Math.Max(Px(4), RowHeight * 0.12f);
        return RectangleF.FromLTRB(X(from), row.Top + inset, Math.Max(X(to) - 1, X(from) + 2), row.Bottom - inset);
    }

    /// <summary>Hours after 5am on this day, as a clock on the wall would show it.</summary>
    private static double Hours(DateTime utc, DateOnly day, TimeZoneInfo zone) =>
        (TimeZoneInfo.ConvertTimeFromUtc(utc, zone) - day.ToDateTime(new TimeOnly(WorkDay.StartHour, 0))).TotalHours;

    private IEnumerable<(Block Block, int Day, RectangleF Bar)> Bars()
    {
        if (week == null)
        {
            yield break;
        }
        foreach (Block block in blocks)
        {
            foreach (DaySlice slice in WorkDay.Slice(block.StartUtc, block.EndUtc ?? nowUtc, block.Zone))
            {
                int day = slice.Day.DayNumber - week.Monday.DayNumber;
                if (day is >= 0 and < 7)
                {
                    double from = Hours(slice.StartUtc, slice.Day, block.Zone);
                    double to = Hours(slice.EndUtc, slice.Day, block.Zone);
                    yield return (block, day, Bar(day, Math.Clamp(from, 0, 24), Math.Clamp(to, 0, 24)));
                }
            }
        }
    }

    private Block? BlockAt(Point point) => Bars().LastOrDefault(b => RectangleF.Inflate(b.Bar, Px(2), Px(2)).Contains(point)).Block;

    private int? DayAt(Point point)
    {
        int day = (int)Math.Floor((point.Y - PlotTop) / RowHeight);
        return point.Y >= PlotTop && day is >= 0 and < 7 ? day : null;
    }

    // Painting

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Theme.Surface);
        if (week == null || Width < Px(300) || Height < Px(120))
        {
            return;
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var bold = new Font(Font, FontStyle.Bold);
        using var small = new Font(Font.FontFamily, Font.SizeInPoints * 0.9f);
        using var grid = new Pen(Theme.Grid);

        DateOnly today = WorkDay.Of(nowUtc, zone);
        for (int i = 0; i < 7; i++)
        {
            PaintRow(g, i, today, bold, small, grid);
        }

        // Hour lines and labels
        int step = X(1) - X(0) >= Px(38) ? 1 : 2;
        for (int hour = 0; hour <= 24; hour += step)
        {
            float x = X(hour);
            g.DrawLine(grid, x, PlotTop, x, Height);
            string label = $"{(hour + WorkDay.StartHour) % 24:00}:00";
            TextRenderer.DrawText(g, label, small, new Rectangle((int)x - Px(30), 0, Px(60), PlotTop), Theme.InkSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        foreach (var (block, _, bar) in Bars())
        {
            PaintBlock(g, block, bar, small);
        }

        int todayRow = today.DayNumber - week.Monday.DayNumber;
        if (todayRow is >= 0 and < 7)
        {
            RectangleF row = Row(todayRow);
            float x = X(Hours(nowUtc, today, zone));
            using var pen = new Pen(Theme.Ink, Px(2));
            g.DrawLine(pen, x, row.Top + 2, x, row.Bottom - 2);
        }

        if (drag is var (day, from, to))
        {
            RectangleF bar = Bar(day, Math.Min(from, to), Math.Max(from, to));
            using var fill = new SolidBrush(Color.FromArgb(90, Theme.Accent));
            g.FillRectangle(fill, bar);
            TextRenderer.DrawText(g, $"{Clock(Math.Min(from, to))} to {Clock(Math.Max(from, to))}", bold,
                new Point((int)bar.Left, (int)bar.Top + Px(4)), Theme.Ink);
        }
    }

    private void PaintRow(Graphics g, int i, DateOnly today, Font bold, Font small, Pen grid)
    {
        DaySummary day = week!.Days[i];
        RectangleF row = Row(i);
        if (day.Day == today || day.Day == SelectedDay)
        {
            using var fill = new SolidBrush(day.Day == SelectedDay ? Theme.AccentTrack : Theme.Today);
            g.FillRectangle(fill, day.Day == SelectedDay ? new RectangleF(0, row.Top, PlotLeft - Px(6), row.Height) : row);
        }

        if (day.DayOff == null)
        {
            using var planned = new SolidBrush(Theme.Planned);
            foreach (PlannedSession session in day.Sessions)
            {
                g.FillRectangle(planned, RectangleF.FromLTRB(
                    X(Math.Clamp(Hours(session.StartUtc, day.Day, zone), 0, 24)), row.Top,
                    X(Math.Clamp(Hours(session.EndUtc, day.Day, zone), 0, 24)), row.Bottom));
            }
        }
        g.DrawLine(grid, 0, row.Top, Width, row.Top);

        int middle = (int)(row.Top + row.Height / 2);
        const TextFormatFlags right = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
        TextRenderer.DrawText(g, $"{day.Day:ddd d MMM}", day.Day == today ? bold : Font,
            new Rectangle(Px(10), (int)row.Top, PlotLeft - Px(10), (int)row.Height), Theme.Ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        string under = day.DayOff is { } off ? $"day off, {off.Short()}"
            : day.Planned > TimeSpan.Zero ? $"of {day.Planned.Short()}" : "";
        bool blank = day.Worked == TimeSpan.Zero && (day.Day > today || day.DayOff != null || day.Planned == TimeSpan.Zero);
        int line = bold.Height;
        int left = PlotRight + Px(16);
        int width = Width - left - Px(10);
        if (!blank)
        {
            TextRenderer.DrawText(g, day.Worked.Short(), bold,
                new Rectangle(left, under == "" ? middle - line / 2 : middle - line, width, line), Theme.Ink, right);
        }
        if (under != "")
        {
            TextRenderer.DrawText(g, under, small, new Rectangle(left, blank ? middle - line / 2 : middle, width, line), Theme.InkSecondary, right);
        }
    }

    private void PaintBlock(Graphics g, Block block, RectangleF bar, Font font)
    {
        int count = Math.Max(1, block.Projects.Count);
        float gap = count > 1 ? Px(2) : 0;
        float height = (bar.Height - gap * (count - 1)) / count;

        for (int i = 0; i < count; i++)
        {
            Project? project = block.Projects.Count == 0 ? null : block.Projects[i];
            Color colour = project == null ? Theme.Untagged : Theme.Of(project);
            var stripe = new RectangleF(bar.Left, bar.Top + i * (height + gap), bar.Width, height);

            using Brush brush = project == null
                ? new HatchBrush(HatchStyle.WideUpwardDiagonal, Theme.UntaggedHatch, colour)
                : new SolidBrush(colour);
            using GraphicsPath path = Rounded(stripe, Px(3));
            g.FillPath(brush, path);

            // Names repeat in the tooltip and the list below, so leave them off where there's no room.
            if (stripe.Width >= Px(44) && stripe.Height >= font.Height)
            {
                string text = project?.DisplayName ?? "Untagged";
                var area = Rectangle.Round(RectangleF.Inflate(stripe, -Px(5), 0));
                const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis
                    | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
                if (project == null)
                {
                    Size size = TextRenderer.MeasureText(g, text, font, area.Size, flags);
                    using var backing = new SolidBrush(colour);
                    g.FillRectangle(backing, area.Left - Px(2), area.Top + (area.Height - size.Height) / 2, Math.Min(size.Width, area.Width) + Px(4), size.Height);
                }
                TextRenderer.DrawText(g, text, font, area, Theme.InkOn(colour), flags);
            }
        }

        if (selected.Contains(block.Id))
        {
            using var ring = new Pen(Theme.Ink, Px(2));
            using GraphicsPath path = Rounded(RectangleF.Inflate(bar, Px(3), Px(3)), Px(5));
            g.DrawPath(ring, path);
        }
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    // Mouse and keyboard

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (week == null || DayAt(e.Location) is not { } day)
        {
            return;
        }

        if (BlockAt(e.Location) is { } block)
        {
            bool add = ModifierKeys.HasFlag(Keys.Control);
            if (add && !selected.Add(block.Id))
            {
                selected.Remove(block.Id);
            }
            else if (!add && !(e.Button == MouseButtons.Right && selected.Contains(block.Id)))
            {
                selected.Clear();
                selected.Add(block.Id);
            }
            Invalidate();
            SelectionChanged?.Invoke();
            if (e.Button == MouseButtons.Right && selected.Count > 0)
            {
                BlockMenuWanted?.Invoke(e.Location);
            }
            return;
        }

        if (e.Button == MouseButtons.Right)
        {
            DayMenuWanted?.Invoke(week.Days[day], e.Location);
        }
        else if (e.X < PlotLeft)
        {
            SelectedDay = SelectedDay == week.Days[day].Day ? null : week.Days[day].Day;
            Select(null);
        }
        else if (e.Button == MouseButtons.Left && e.X <= PlotRight)
        {
            Select(null);
            double at = Snap(HoursAt(e.X));
            drag = (day, at, at);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (drag is var (day, from, _))
        {
            drag = (day, from, Snap(HoursAt(e.X)));
            Invalidate();
            return;
        }

        Block? block = week == null ? null : BlockAt(e.Location);
        Cursor = block != null || (e.X < PlotLeft && e.Y > PlotTop) ? Cursors.Hand : Cursors.Default;
        string text = block == null ? "" : Describe(block, nowUtc);
        if (text != tipText)
        {
            tipText = text;
            tip.SetToolTip(this, text);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (drag is not var (day, from, to))
        {
            return;
        }
        drag = null;
        Invalidate();
        if (Math.Abs(to - from) * 60 >= SnapMinutes)
        {
            DateTime start = week!.Days[day].Day.ToDateTime(new TimeOnly(WorkDay.StartHour, 0));
            RangeDrawn?.Invoke(new TimeRange(
                WorkDay.ToUtc(start.AddMinutes(Math.Round(Math.Min(from, to) * 60)), zone),
                WorkDay.ToUtc(start.AddMinutes(Math.Round(Math.Max(from, to) * 60)), zone)));
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button == MouseButtons.Left && BlockAt(e.Location) is { } block)
        {
            BlockOpened?.Invoke(block);
        }
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Left or Keys.Right && blocks.Count > 0)
        {
            int current = blocks.FindIndex(b => selected.Contains(b.Id));
            int next = e.KeyCode == Keys.Right ? current + 1 : current < 0 ? blocks.Count - 1 : current - 1;
            Select(blocks[Math.Clamp(next, 0, blocks.Count - 1)].Id);
        }
        else if (e.KeyCode == Keys.Enter && Selection is [var only])
        {
            BlockOpened?.Invoke(only);
        }
    }

    private static double Snap(double hours) => Math.Round(hours * 60 / SnapMinutes) * SnapMinutes / 60;
    private static string Clock(double hoursFrom5) => $"{DateTime.MinValue.AddHours(WorkDay.StartHour).AddMinutes(Math.Round(hoursFrom5 * 60)):HH:mm}";

    public static string Describe(Block block, DateTime nowUtc)
    {
        DateTime start = TimeZoneInfo.ConvertTimeFromUtc(block.StartUtc, block.Zone);
        string end = block.EndUtc is { } e ? $"{TimeZoneInfo.ConvertTimeFromUtc(e, block.Zone):HH:mm}" : "now";
        var lines = new List<string> { $"{start:ddd d MMM}, {start:HH:mm} to {end} ({((block.EndUtc ?? nowUtc) - block.StartUtc).Short()})" };
        lines.AddRange(block.Projects.Count == 0 ? ["Untagged"] : block.Projects.Select(p => p.DisplayName));
        if (block.Note != "")
        {
            lines.Add($"“{block.Note}”");
        }
        if (block.TimeZoneId != TimeZoneInfo.Local.Id)
        {
            lines.Add($"Local time in {block.Zone.DisplayName}");
        }
        return string.Join(Environment.NewLine, lines);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tip.Dispose();
        }
        base.Dispose(disposing);
    }
}
