using Timed.Core;
using Timed.Core.Data;
using Timed.Core.Hours;

namespace Timed.Forms;

/// <summary>Adds a block, or changes one's times, projects and note.</summary>
internal class BlockForm : Dialog
{
    private readonly Tracker tracker;
    private readonly Block block;
    private readonly DateTimePicker start;
    private readonly DateTimePicker end;
    private readonly DateTime shownStart;
    private readonly DateTime shownEnd;
    private readonly TextBox note = new() { Width = 330 };
    private readonly Label projects = MakeLabel("");
    private readonly Label duration = MakeLabel("", secondary: true);
    private List<int> projectIds;

    /// <param name="block">An existing block, or one with no id to add.</param>
    public BlockForm(Tracker tracker, Block block) : base(block.Id == 0 ? "Add block" : "Edit block")
    {
        this.tracker = tracker;
        this.block = block;
        projectIds = [.. block.Projects.Select(p => p.Id)];

        start = MakeTimePicker(TimeZoneInfo.ConvertTimeFromUtc(block.StartUtc, block.Zone));
        end = MakeTimePicker(TimeZoneInfo.ConvertTimeFromUtc(block.EndUtc ?? tracker.Now, block.Zone));
        end.Enabled = block.EndUtc != null;
        (shownStart, shownEnd) = (start.Value, end.Value);
        note.Text = block.Note;
        projects.MaximumSize = new Size(330, 0);

        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true };
        void Row(string label, Control control) => grid.Controls.AddRange([MakeLabel(label), control]);

        Row("Start", start);
        Row("End", end);
        Row("", duration);
        Row("Projects", projects);
        Row("", MakeButton("Choose projects…", ChooseProjects));
        Row("Note", note);
        if (block.TimeZoneId != tracker.Zone.Id)
        {
            Row("", MakeLabel($"Times are in {block.Zone.DisplayName}", secondary: true));
        }
        Body.Controls.Add(grid);

        start.ValueChanged += (_, _) => ShowDuration();
        end.ValueChanged += (_, _) => ShowDuration();
        AddButton("Save", () => CloseAfter(Save), accept: true);
        AddCancel();
        ShowDuration();
        ShowProjects();
        FinishLayout();
    }

    // Untouched times keep their exact value. Imported ones have seconds that the picker doesn't show.
    private DateTime StartUtc => start.Value == shownStart ? block.StartUtc : Tracker.WholeMinute(WorkDay.ToUtc(start.Value, block.Zone));
    private DateTime? EndUtc => block.EndUtc == null || end.Value == shownEnd ? block.EndUtc : Tracker.WholeMinute(WorkDay.ToUtc(end.Value, block.Zone));

    private void ShowDuration()
    {
        TimeSpan time = (EndUtc ?? tracker.Now) - StartUtc;
        duration.Text = time < TimeSpan.Zero ? "The end is before the start" : time.Short() + (block.EndUtc == null ? " so far, still running" : "");
    }

    private void ShowProjects()
    {
        var names = tracker.Projects().Where(p => projectIds.Contains(p.Id)).Select(p => p.DisplayName).ToList();
        projects.Text = names.Count == 0 ? "Untagged" : string.Join(", ", names);
    }

    private void ChooseProjects()
    {
        using var form = new TagForm(tracker, "Choose projects", projectIds, null);
        if (form.ShowDialog(this) == DialogResult.OK)
        {
            projectIds = [.. form.ProjectIds];
            ShowProjects();
        }
    }

    private void Save()
    {
        if (block.Id != 0)
        {
            tracker.Edit(block.Id, StartUtc, EndUtc, note.Text.Trim(), projectIds);
        }
        else
        {
            tracker.Add(StartUtc, EndUtc!.Value, note.Text.Trim(), projectIds);
        }
    }
}
