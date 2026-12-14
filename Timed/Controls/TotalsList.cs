namespace Timed.Controls;

/// <summary>A row in a <see cref="TotalsList"/>. The swatch is optional.</summary>
internal record TotalsRow(string Name, string Value, Color? Swatch = null, object? Tag = null);

/// <summary>A titled list of names and times.</summary>
internal class TotalsList : UserControl
{
    private readonly Label title = new() { Dock = DockStyle.Top, AutoSize = true, UseMnemonic = false, Padding = new Padding(2, 4, 0, 6) };
    private readonly ListBox list = new()
    {
        Dock = DockStyle.Fill,
        DrawMode = DrawMode.OwnerDrawFixed,
        BorderStyle = BorderStyle.None,
        IntegralHeight = false,
        SelectionMode = SelectionMode.One,
    };

    public event Action<TotalsRow>? RowClicked;

    public TotalsList()
    {
        title.Font = new Font(Font, FontStyle.Bold);
        list.BackColor = Theme.Window;
        Controls.Add(list);
        Controls.Add(title);
        list.DrawItem += List_DrawItem;
        list.MouseClick += (_, e) =>
        {
            if (list.IndexFromPoint(e.Location) is var i and >= 0 && i < list.Items.Count)
            {
                RowClicked?.Invoke((TotalsRow)list.Items[i]);
            }
        };
    }

    public void SetRows(string heading, IEnumerable<TotalsRow> rows)
    {
        title.Text = heading;
        list.AccessibleName = heading;
        object[] items = [.. rows];
        if (!items.SequenceEqual(list.Items.Cast<object>())) // Keeps the scroll position when nothing has changed.
        {
            list.BeginUpdate();
            list.Items.Clear();
            list.Items.AddRange(items);
            list.EndUpdate();
        }
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        list.ItemHeight = Font.Height + LogicalToDeviceUnits(6); // Owner-drawn lists don't scale this themselves.
        base.OnLayout(e);
    }

    private void List_DrawItem(object? sender, DrawItemEventArgs e)
    {
        using var back = new SolidBrush(Theme.Window);
        e.Graphics.FillRectangle(back, e.Bounds);
        if (e.Index < 0)
        {
            return;
        }
        var row = (TotalsRow)list.Items[e.Index];
        int size = e.Bounds.Height;
        int left = e.Bounds.Left + LogicalToDeviceUnits(2);
        if (row.Swatch is { } colour)
        {
            using var fill = new SolidBrush(colour);
            e.Graphics.FillRectangle(fill, left, e.Bounds.Top + size / 4, size / 2, size / 2);
            left += size * 3 / 4;
        }

        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        int valueWidth = TextRenderer.MeasureText(row.Value, Font).Width + LogicalToDeviceUnits(8);
        int split = e.Bounds.Right - valueWidth;
        TextRenderer.DrawText(e.Graphics, row.Name, Font, Rectangle.FromLTRB(left, e.Bounds.Top, split, e.Bounds.Bottom), Theme.Ink, flags);
        TextRenderer.DrawText(e.Graphics, row.Value, Font, Rectangle.FromLTRB(split, e.Bounds.Top, e.Bounds.Right, e.Bounds.Bottom), Theme.Ink, flags | TextFormatFlags.Right);
    }
}
