using Timed.Core;
using Timed.Core.Data;
using Timed.Core.Hours;

namespace Timed.Forms;

/// <summary>Takes a break, or a gap, out of the middle of a block.</summary>
internal class CutForm : Dialog
{
    public CutForm(Tracker tracker, Block block) : base("Take time out")
    {
        DateTime blockEnd = block.EndUtc ?? tracker.Now;
        DateTime middle = Tracker.WholeMinute(block.StartUtc + (blockEnd - block.StartUtc) / 2);
        TimeSpan length = TimeSpan.FromMinutes(Math.Clamp(Math.Floor((blockEnd - middle).TotalMinutes), 1, 30));

        var from = MakeTimePicker(TimeZoneInfo.ConvertTimeFromUtc(middle, block.Zone));
        var to = MakeTimePicker(TimeZoneInfo.ConvertTimeFromUtc(middle + length, block.Zone));
        var what = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
        var breaks = tracker.Projects().FindAll(p => !p.CountsTowardsHours && !p.Hidden);
        what.Items.AddRange([.. breaks.OrderByDescending(p => p.Name == Defaults.Lunch), "Nothing, leave a gap"]);
        what.SelectedIndex = 0;

        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true };
        grid.Controls.AddRange([MakeLabel("From"), from, MakeLabel("To"), to, MakeLabel("It was"), what]);
        Body.Controls.Add(grid);

        // Moving the start keeps the length, so a 30 minute lunch stays 30 minutes.
        DateTime lastFrom = from.Value;
        from.ValueChanged += (_, _) =>
        {
            to.Value += from.Value - lastFrom;
            lastFrom = from.Value;
        };

        AddButton("Take out", () => CloseAfter(() => tracker.CutOut(block.Id,
            Tracker.WholeMinute(WorkDay.ToUtc(from.Value, block.Zone)), Tracker.WholeMinute(WorkDay.ToUtc(to.Value, block.Zone)),
            (what.SelectedItem as Project)?.Id)), accept: true);
        AddCancel();
        FinishLayout();
    }
}
