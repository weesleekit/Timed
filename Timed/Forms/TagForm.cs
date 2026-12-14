using Timed.Controls;
using Timed.Core;
using Timed.Core.Data;

namespace Timed.Forms;

/// <summary>
/// Picks projects. Built for the keyboard: type to search, Enter to tick, and Enter again with nothing typed to finish.
/// </summary>
internal class TagForm : Dialog
{
    private abstract record Choice(string Text);
    private record ProjectChoice(Project Project) : Choice(Project.DisplayName);
    private record WorkItemChoice(WorkItem Item) : Choice($"#{Item.Id} {Item.Title}");
    private record NewChoice(string Name) : Choice($"Create “{Name}”");

    private readonly Tracker tracker;
    private readonly List<Choice> all;
    private readonly HashSet<int> ticked;
    private readonly bool hasNote;
    private readonly TextBox search = new() { Dock = DockStyle.Top, AccessibleName = "Search" };
    private readonly TextBox note = new() { Dock = DockStyle.Top, PlaceholderText = "Note (optional)" };
    private readonly ListBox list = new()
    {
        Dock = DockStyle.Fill,
        DrawMode = DrawMode.OwnerDrawFixed,
        IntegralHeight = false,
        BackColor = Theme.Surface,
    };

    public IReadOnlyCollection<int> ProjectIds => ticked;
    public string? Note => hasNote ? note.Text.Trim() : null;

    /// <param name="currentNote">Null hides the note box, for tagging several blocks at once.</param>
    public TagForm(Tracker tracker, string title, IEnumerable<int> current, string? currentNote) : base(title)
    {
        this.tracker = tracker;
        ticked = [.. current];
        hasNote = currentNote != null;

        // Ticked first, then most recent. Breaks go last because they have their own buttons.
        all =
        [
            .. tracker.Projects().Where(p => !p.Hidden || ticked.Contains(p.Id))
                .OrderByDescending(p => ticked.Contains(p.Id)).ThenByDescending(p => p.CountsTowardsHours)
                .Select(p => new ProjectChoice(p)),
            .. tracker.UnusedWorkItems().Select(w => new WorkItemChoice(w)),
        ];

        ClientSize = new Size(520, hasNote ? 500 : 470);
        Body.AutoSize = false;
        Body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Body.Controls.Add(MakeLabel("Type to search or add a project. Enter ticks it, and Enter again finishes.", secondary: true), 0, 0);
        Body.Controls.Add(search, 0, 1);
        Body.Controls.Add(list, 0, 2);
        Body.Controls.Add(note, 0, 3);
        note.Visible = hasNote;
        note.Text = currentNote ?? "";

        AddButton("OK", Accept);
        AddCancel();

        search.TextChanged += (_, _) => Filter();
        search.KeyDown += Search_KeyDown;
        note.KeyDown += (_, e) => AcceptOnEnter(e);
        list.DrawItem += List_DrawItem;
        list.MouseClick += (_, e) => Toggle(list.IndexFromPoint(e.Location));
        list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Space)
            {
                Toggle(list.SelectedIndex);
                e.SuppressKeyPress = true;
            }
            AcceptOnEnter(e);
        };
        Filter();
        FinishLayout();
        ActiveControl = search;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        list.ItemHeight = Font.Height + LogicalToDeviceUnits(9); // Owner-drawn lists don't scale this themselves.
    }

    private void Filter()
    {
        string[] words = search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string name = search.Text.Trim();
        var matches = all.Where(c => words.All(w => c.Text.Contains(w, StringComparison.CurrentCultureIgnoreCase))).ToList<object>();
        if (name != "" && !all.OfType<ProjectChoice>().Any(c => string.Equals(c.Project.Name, name, StringComparison.CurrentCultureIgnoreCase)))
        {
            matches.Add(new NewChoice(name));
        }

        list.BeginUpdate();
        list.Items.Clear();
        list.Items.AddRange([.. matches]);
        list.SelectedIndex = name != "" && list.Items.Count > 0 ? 0 : -1;
        list.EndUpdate();
    }

    private void Search_KeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Down or Keys.Up when list.Items.Count > 0:
                list.SelectedIndex = Math.Clamp(list.SelectedIndex + (e.KeyCode == Keys.Down ? 1 : -1), 0, list.Items.Count - 1);
                e.SuppressKeyPress = true;
                break;
            case Keys.Enter when !e.Control && list.SelectedIndex >= 0:
                Toggle(list.SelectedIndex);
                e.SuppressKeyPress = true;
                break;
            default:
                AcceptOnEnter(e);
                break;
        }
    }

    private void AcceptOnEnter(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            Accept();
        }
    }

    private void Accept() => DialogResult = DialogResult.OK;

    private void Toggle(int index)
    {
        if (index < 0 || index >= list.Items.Count)
        {
            return;
        }
        Try(this, () =>
        {
            var choice = (Choice)list.Items[index];
            if (choice is not ProjectChoice existing)
            {
                Project project = choice is WorkItemChoice w ? tracker.UseWorkItem(w.Item) : tracker.CreateProject(((NewChoice)choice).Name);
                all.Remove(choice);
                all.RemoveAll(c => c is ProjectChoice p && p.Project.Id == project.Id);
                existing = new ProjectChoice(project);
                all.Insert(0, existing);
            }
            if (!ticked.Remove(existing.Project.Id))
            {
                ticked.Add(existing.Project.Id);
            }
        });

        int top = list.TopIndex;
        if (search.Text != "")
        {
            search.Clear();
            search.Focus();
        }
        else
        {
            Filter();
            list.TopIndex = Math.Min(top, Math.Max(0, list.Items.Count - 1));
        }
    }

    private void List_DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0)
        {
            return;
        }
        using var fill = new SolidBrush(e.State.HasFlag(DrawItemState.Selected) ? Theme.AccentTrack : Theme.Surface);
        e.Graphics.FillRectangle(fill, e.Bounds);

        var choice = (Choice)list.Items[e.Index];
        Project? project = (choice as ProjectChoice)?.Project;
        int size = e.Bounds.Height;
        string mark = choice is NewChoice ? "+" : project != null && ticked.Contains(project.Id) ? "✓" : "";
        TextRenderer.DrawText(e.Graphics, mark, Font, new Rectangle(e.Bounds.Left, e.Bounds.Top, size, size), Theme.Ink,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        int left = e.Bounds.Left + size;
        int swatch = size / 2;
        if (project != null)
        {
            using var colour = new SolidBrush(Theme.Of(project));
            e.Graphics.FillRectangle(colour, left, e.Bounds.Top + size / 4, swatch, swatch);
        }
        left += swatch + size / 4;

        string side = choice switch
        {
            WorkItemChoice w => $"{w.Item.Type}, {w.Item.State}",
            ProjectChoice { Project.CountsTowardsHours: false } => "doesn't count towards hours",
            _ => "",
        };
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        int sideWidth = side == "" ? 0 : TextRenderer.MeasureText(side, Font).Width + size / 4;
        TextRenderer.DrawText(e.Graphics, choice.Text, Font,
            Rectangle.FromLTRB(left, e.Bounds.Top, e.Bounds.Right - sideWidth, e.Bounds.Bottom), Theme.Ink, flags);
        TextRenderer.DrawText(e.Graphics, side, Font,
            Rectangle.FromLTRB(e.Bounds.Right - sideWidth, e.Bounds.Top, e.Bounds.Right, e.Bounds.Bottom), Theme.InkSecondary, flags | TextFormatFlags.Right);
    }
}
