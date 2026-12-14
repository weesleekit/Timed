using Timed.Core;
using Timed.Core.Data;
using Timed.Core.Hours;

namespace Timed.Forms;

/// <summary>Splits a block in two, so each half can have its own projects.</summary>
internal class SplitForm : Dialog
{
    public SplitForm(Tracker tracker, Block block) : base("Split block")
    {
        DateTime middle = Tracker.WholeMinute(block.StartUtc + ((block.EndUtc ?? tracker.Now) - block.StartUtc) / 2);
        var at = MakeTimePicker(TimeZoneInfo.ConvertTimeFromUtc(middle, block.Zone));

        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true };
        grid.Controls.AddRange([MakeLabel("Split at"), at]);
        Body.Controls.Add(grid);
        AddButton("Split", () => CloseAfter(() => tracker.Split(block.Id, Tracker.WholeMinute(WorkDay.ToUtc(at.Value, block.Zone)))), accept: true);
        AddCancel();
        FinishLayout();
    }
}
