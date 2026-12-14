using Timed.Core;
using Timed.Core.Hours;

namespace Timed.Forms;

/// <summary>
/// Brings in history from the old version. That only stored UTC, so it asks where the work was done to get the days right.
/// </summary>
internal class ImportForm : Dialog
{
    private ImportForm(Tracker tracker, List<LegacyActivity> activities) : base("Import old data")
    {
        DateTime last = activities.Max(a => a.EndUtc);
        var mainZone = MakeZoneList("GMT Standard Time");
        var laterZone = MakeZoneList(tracker.Zone.Id);
        var moved = new CheckBox { Text = "From this day on, it was recorded in", AutoSize = true, Margin = new Padding(3, 12, 3, 3) };
        var movedOn = new DateTimePicker { Width = 210, Enabled = false, Value = last.Date };
        laterZone.Enabled = false;
        moved.CheckedChanged += (_, _) => movedOn.Enabled = laterZone.Enabled = moved.Checked;

        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Body.Controls.AddRange([
            MakeLabel($"{activities.Count:N0} activities, from {activities.Min(a => a.StartUtc):d MMM yyyy} to {last:d MMM yyyy}."),
            MakeLabel("Recorded in"), mainZone, moved, movedOn, laterZone]);

        AddButton("Import", () => CloseAfter(() =>
        {
            var (early, late) = ((TimeZoneInfo)mainZone.SelectedItem!, (TimeZoneInfo)laterZone.SelectedItem!);
            DateTime switchUtc = moved.Checked ? WorkDay.StartUtc(DateOnly.FromDateTime(movedOn.Value), late) : DateTime.MaxValue;
            int added = tracker.Import(activities, start => start < switchUtc ? early : late);
            int skipped = activities.Count - added;
            MessageBox.Show(this, $"Imported {added:N0} blocks." + (skipped == 0 ? "" : $" Skipped {skipped:N0} that were empty or already here."),
                "Timed", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }), accept: true);
        AddCancel();
        FinishLayout();
    }

    private static ComboBox MakeZoneList(string selectedId)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420 };
        box.Items.AddRange([.. TimeZoneInfo.GetSystemTimeZones()]);
        box.SelectedItem = box.Items.Cast<TimeZoneInfo>().FirstOrDefault(z => z.Id == selectedId) ?? box.Items[0];
        return box;
    }

    /// <summary>Reads the file and asks about it. Does nothing if there's nothing in it.</summary>
    public static void Run(IWin32Window owner, Tracker tracker, string path)
    {
        List<LegacyActivity> activities = [];
        if (Try(owner, () => activities = LegacyImport.Read(path)) && activities.Count > 0)
        {
            using var form = new ImportForm(tracker, activities);
            form.ShowDialog(owner);
        }
    }
}
