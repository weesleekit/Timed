using Timed.Controls;
using Timed.Core.Data;

namespace Timed.Forms;

internal partial class MainForm
{
    private readonly System.Windows.Forms.Timer ticker = new() { Interval = 1000 };
    private readonly ToolTip tips = new();
    private readonly NotifyIcon tray = new() { Icon = Theme.AppIcon, Visible = true };

    private readonly Label state = MakeHeading();
    private readonly Label stateDetail = MakeLine();
    private readonly FlowLayoutPanel recordButtons = new() { Dock = DockStyle.Top, WrapContents = true, Margin = new Padding(0, 4, 0, 0) };
    private readonly Label weekHours = MakeHeading();
    private readonly WeekMeter meter = new() { Dock = DockStyle.Top, Height = 22, Margin = new Padding(3, 2, 3, 2) };
    private readonly Label weekPace = MakeLine();
    private readonly Label weekOutlook = MakeLine();
    private readonly Label weekTitle = MakeLine();
    private readonly Label status = MakeLine();
    private readonly TimelineControl timeline = new() { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 8) };
    private readonly Label selectionText = new() { Dock = DockStyle.Fill, UseMnemonic = false, Margin = new Padding(3, 6, 3, 3) };
    private readonly TotalsList projectTotals = new() { Dock = DockStyle.Fill };
    private readonly TotalsList recentWeeks = new() { Dock = DockStyle.Fill };

    private Button todayButton = null!;
    private Button tagButton = null!;
    private Button editButton = null!;
    private Button cutButton = null!;
    private Button splitButton = null!;
    private Button deleteButton = null!;
    private Button untaggedButton = null!;
    private string shownButtons = "";

    private static Label MakeHeading() => new()
    {
        AutoSize = true,
        UseMnemonic = false,
        Font = new Font("Segoe UI Semibold", 16),
        Margin = new Padding(0, 0, 3, 2),
    };

    private static Label MakeLine() => new()
    {
        AutoSize = false,
        AutoEllipsis = true,
        Dock = DockStyle.Top,
        Height = 20,
        UseMnemonic = false,
        Margin = new Padding(3, 2, 3, 0),
    };

    private void BuildLayout()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Timed";
        Icon = Theme.AppIcon;
        BackColor = Theme.Window;
        ForeColor = Theme.Ink;
        ClientSize = new Size(1180, 760);
        MinimumSize = new Size(900, 620);
        StartPosition = FormStartPosition.CenterScreen;

        var now = Column(state, stateDetail, recordButtons);
        var week = Column(weekHours, meter, weekPace, weekOutlook);
        TableLayoutPanel top = Columns(50, 50);
        top.Dock = DockStyle.Top;
        top.AutoSize = true;
        top.Controls.Add(now, 0, 0);
        top.Controls.Add(week, 1, 0);

        todayButton = Dialog.MakeButton("This week", () => ViewWeek(CurrentMonday));
        Button add = Dialog.MakeButton("Add block…", () => AddBlock(null));
        Button projects = Dialog.MakeButton("Manage projects…", () => ShowDialogAndDispose(new ProjectsForm(tracker)));
        Button settings = Dialog.MakeButton("Settings…", OpenSettings);
        var nav = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 7, Margin = new Padding(0, 8, 0, 0) };
        for (int i = 0; i < 7; i++)
        {
            nav.ColumnStyles.Add(i == 3 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.AutoSize));
        }
        weekTitle.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        weekTitle.Dock = DockStyle.None;
        Control[] navControls = [Narrow("◀", "Previous week", () => ViewWeek(viewedMonday.AddDays(-7))), todayButton,
            Narrow("▶", "Next week", () => ViewWeek(viewedMonday.AddDays(7))), weekTitle, add, projects, settings];
        for (int i = 0; i < navControls.Length; i++)
        {
            nav.Controls.Add(navControls[i], i, 0);
        }

        tagButton = Dialog.MakeButton("Projects…", () => TagBlocks(timeline.Selection));
        editButton = Dialog.MakeButton("Edit…", () => Edit(timeline.Selection[0]));
        cutButton = Dialog.MakeButton("Take time out…", () => CutOut(timeline.Selection[0]));
        splitButton = Dialog.MakeButton("Split…", () => Split(timeline.Selection[0]));
        deleteButton = Dialog.MakeButton("Delete", DeleteSelected);
        untaggedButton = Dialog.MakeButton("Show next untagged", SelectNextUntagged);
        // Fixed columns, because a flow panel shuffles buttons that start out hidden.
        var selectionButtons = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Bottom, ColumnCount = 6 };
        Button[] blockButtons = [tagButton, editButton, cutButton, splitButton, deleteButton, untaggedButton];
        for (int i = 0; i < blockButtons.Length; i++)
        {
            selectionButtons.Controls.Add(blockButtons[i], i, 0);
        }
        var selection = new Panel { Dock = DockStyle.Fill };
        selection.Controls.Add(selectionText);
        selection.Controls.Add(selectionButtons);

        TableLayoutPanel bottom = Columns(42, 34, 24);
        bottom.Dock = DockStyle.Fill;
        bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        bottom.Controls.Add(selection, 0, 0);
        bottom.Controls.Add(projectTotals, 1, 0);
        bottom.Controls.Add(recentWeeks, 2, 0);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(14, 10, 14, 4) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 170));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        foreach (Control control in new Control[] { top, nav, timeline, bottom, status })
        {
            root.Controls.Add(control);
        }
        Controls.Add(root);

        recordButtons.SizeChanged += (_, _) => FitRecordButtons();
        tips.SetToolTip(meter, "The line marks where your pattern says you'd be by now.");
        timeline.SelectionChanged += ShowSelection;
        timeline.BlockOpened += Edit;
        timeline.RangeDrawn += AddBlock;
        timeline.BlockMenuWanted += ShowBlockMenu;
        timeline.DayMenuWanted += ShowDayMenu;
        timeline.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete)
            {
                DeleteSelected();
            }
        };
        recentWeeks.RowClicked += row => ViewWeek((DateOnly)row.Tag!);

        tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ShowWindow();
            }
        };
        tray.ContextMenuStrip = new ContextMenuStrip();
        tray.ContextMenuStrip.Opening += (_, e) =>
        {
            FillTrayMenu(tray.ContextMenuStrip.Items);
            e.Cancel = false;
        };

        ResumeLayout(false);
        PerformLayout();
    }

    private static TableLayoutPanel Column(params Control[] controls)
    {
        var column = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, Margin = new Padding(0, 0, 12, 0) };
        column.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        column.Controls.AddRange(controls);
        return column;
    }

    private static TableLayoutPanel Columns(params int[] percentages)
    {
        var columns = new TableLayoutPanel { ColumnCount = percentages.Length, Margin = Padding.Empty };
        foreach (int percentage in percentages)
        {
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, percentage));
        }
        return columns;
    }

    private static Button Narrow(string text, string name, Action click)
    {
        Button button = Dialog.MakeButton(text, click);
        button.MinimumSize = new Size(34, 30);
        button.Padding = new Padding(0, 3, 0, 3);
        button.AccessibleName = name;
        return button;
    }

    /// <summary>What can be done right now. The same list makes the buttons and the notification area menu.</summary>
    private List<(string Text, Action Click)> Actions()
    {
        if (running == null)
        {
            var actions = new List<(string, Action)> { ("Start", () => StartAt(tracker.Now)) };
            if (lastEnd is { } end && tracker.Now - end > TimeSpan.FromMinutes(1) && tracker.Now - end < TimeSpan.FromHours(12))
            {
                actions.Add(($"Start from {Clock(end)}", () => StartAt(end)));
            }
            return actions;
        }
        if (!running.CountsTowardsHours)
        {
            return [("Back to work", () => BackToWork(tracker.Now)), ("Stop", () => StopAt(tracker.Now))];
        }
        return
        [
            ("Stop", () => StopAt(tracker.Now)),
            ("Projects…", () => TagBlocks([running])),
            ("New block", NewBlock),
            .. breaks.Select(b => (b.Name, (Action)(() => StartBreak(b)))),
        ];
    }

    /// <summary>Only rebuilds the buttons when they'd be different, so a click is never lost to a refresh.</summary>
    private void ShowRecording()
    {
        var actions = Actions();
        string wanted = $"{running?.Id}|{string.Join('|', actions.Select(a => a.Text))}";
        if (wanted == shownButtons)
        {
            return;
        }
        shownButtons = wanted;

        recordButtons.SuspendLayout();
        foreach (Control old in recordButtons.Controls.Cast<Control>().ToList())
        {
            old.Dispose();
        }
        foreach (var (text, click) in actions)
        {
            recordButtons.Controls.Add(ScaledButton(text, click));
        }
        Button earlier = ScaledButton(running == null ? "Start earlier ▾" : "Stop earlier ▾", () => { });
        earlier.Click += (_, _) => ShowEarlierMenu(earlier);
        recordButtons.Controls.Add(earlier);
        ((Button)recordButtons.Controls[0]).Font = new Font(Font, FontStyle.Bold);
        recordButtons.ResumeLayout();
        FitRecordButtons();
    }

    /// <summary>Makes room for a second row of buttons in a narrow window. AutoSize always leaves room for one.</summary>
    private void FitRecordButtons() => recordButtons.Height = recordButtons.GetPreferredSize(new Size(recordButtons.Width, 0)).Height;

    /// <summary>Buttons made after the window opens miss its automatic scaling.</summary>
    private Button ScaledButton(string text, Action click)
    {
        Button button = Dialog.MakeButton(text, click);
        if (IsHandleCreated)
        {
            float scale = DeviceDpi / 96f;
            button.Scale(new SizeF(scale, scale));
        }
        return button;
    }

    private void ShowEarlierMenu(Control button)
    {
        var menu = new ContextMenuStrip();
        DateTime now = tracker.Now;
        DateTime earliest = running?.StartUtc ?? lastEnd ?? DateTime.MinValue;
        foreach (int minutes in new[] { 5, 10, 15, 20, 30, 45, 60, 90, 120 })
        {
            DateTime at = now.AddMinutes(-minutes);
            if (at > earliest)
            {
                menu.Items.Add($"{minutes} minutes ago, at {Clock(at)}", null, (_, _) =>
                {
                    if (running == null)
                    {
                        StartAt(at);
                    }
                    else
                    {
                        StopAt(at);
                    }
                });
            }
        }
        if (menu.Items.Count > 0)
        {
            menu.Items.Add(new ToolStripSeparator());
        }
        menu.Items.Add("Choose a time…", null, (_, _) => ChooseTime());
        menu.Show(button, new Point(0, button.Height));
    }

    private void FillTrayMenu(ToolStripItemCollection items)
    {
        items.Clear();
        items.Add("Open Timed", null, (_, _) => ShowWindow());
        items.Add(new ToolStripSeparator());
        foreach (var (text, click) in Actions())
        {
            items.Add(text.Replace("&", "&&"), null, (_, _) => click());
        }
        items.Add(new ToolStripSeparator());
        items.Add("Exit", null, (_, _) => Exit());
    }
}
