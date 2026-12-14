using Microsoft.Win32;
using Timed.Controls;
using Timed.Core;
using Timed.Core.Data;
using Timed.Core.Hours;

namespace Timed.Forms;

/// <summary>The main window: recording controls, progress through the week, and the timeline. Layout is in MainForm.Layout.cs.</summary>
internal partial class MainForm : Form
{
    private static readonly TimeSpan WorkItemInterval = TimeSpan.FromMinutes(30);

    private readonly TimedStore store;
    private readonly Tracker tracker;
    private readonly string folder;
    private readonly WorkItemSync sync;
    private readonly Backups backups;
    private readonly bool usualFolder;
    private readonly IdleWatcher idle = new();
    private readonly StartReminder reminder = new();

    private Block? running;
    private DateTime? lastEnd;
    private WeekSummary thisWeek;
    private DateOnly viewedMonday;
    private List<Block> viewedBlocks = [];
    private List<Project> breaks = [];
    private TimeSpan idleThreshold;
    private DateTime lastRefresh;
    private DateTime lastSync;
    private PromptForm? prompt;
    private int? promptBlock;
    private bool remindToStart;
    private bool backupsOff;
    private bool startHidden;
    private Block? interrupted;
    private bool exiting;
    private bool explainedTray;

    public MainForm(TimedStore store, Tracker tracker, string folder, bool usualFolder, bool startHidden)
    {
        this.store = store;
        this.tracker = tracker;
        this.folder = folder;
        sync = new WorkItemSync(tracker);
        backups = new Backups(store, tracker);
        this.usualFolder = usualFolder;
        viewedMonday = CurrentMonday;
        thisWeek = tracker.Week(viewedMonday);

        BuildLayout();
        tracker.Changed += RefreshData;
        SystemEvents.TimeChanged += OnClockChanged;
        RefreshData();
        ticker.Tick += (_, _) => Tick();
        ticker.Start();

        // Still running means the app didn't get to close properly last time. There's a question to ask, so don't start out
        // of sight. Noted now because the window might not be opened until something else is being recorded.
        interrupted = running;
        this.startHidden = startHidden && interrupted == null;
        ApplyStartup();
    }

    private DateOnly CurrentMonday => WorkDay.MondayOf(WorkDay.Of(tracker.Now, tracker.Zone));

    private string Clock(DateTime utc) => $"{TimeZoneInfo.ConvertTimeFromUtc(utc, tracker.Zone):HH:mm}";

    private bool Do(Action action) => Dialog.Try(this, action);

    // Refreshing

    private void RefreshData()
    {
        lastRefresh = Tracker.WholeMinute(tracker.Now);
        DateOnly monday = CurrentMonday;
        if (viewedMonday == thisWeek.Monday)
        {
            viewedMonday = monday; // Move on when a new week starts.
        }

        running = tracker.Running();
        lastEnd = tracker.LastEnd();
        Settings settings = tracker.Settings();
        idleThreshold = TimeSpan.FromMinutes(settings.IdleMinutes);
        remindToStart = settings.RemindToStart;
        backupsOff = settings.BackupFolder == "";
        breaks = tracker.Projects().Where(p => !p.CountsTowardsHours && !p.Hidden).OrderBy(p => p.Id).Take(4).ToList();
        thisWeek = tracker.Week(monday);
        viewedBlocks = tracker.BlocksBetween(viewedMonday, viewedMonday.AddDays(6));
        WeekSummary viewed = viewedMonday == monday ? thisWeek : tracker.Week(viewedMonday, viewedBlocks);

        timeline.SetData(viewed, viewedBlocks, lastRefresh, tracker.Zone);
        meter.SetData(thisWeek);
        weekHours.Text = $"{thisWeek.Worked.Short()} of {thisWeek.Target.Short()} this week";
        weekOutlook.Text = Wording.Outlook(thisWeek, weekIsOver: false);

        DateOnly sunday = viewedMonday.AddDays(6);
        weekTitle.Text = $"{viewedMonday:d MMM} to {sunday:d MMM yyyy}"
            + (viewedMonday < monday ? $"   {viewed.Worked.Short()} worked. {Wording.Outlook(viewed, weekIsOver: true)}" : "");
        todayButton.Enabled = viewedMonday != monday;

        ShowRecentWeeks(monday);
        ShowRecording();
        ShowSelection();
        ShowRunningTime();
    }

    private void ShowRecentWeeks(DateOnly monday)
    {
        var weeks = Enumerable.Range(0, 12).Select(i => tracker.Week(monday.AddDays(-7 * i)))
            .Where(w => w.Worked > TimeSpan.Zero || w.Monday == monday);
        recentWeeks.SetRows("Recent weeks", weeks.Select(w =>
        {
            string difference = w.Monday == monday ? "so far"
                : w.Remaining > TimeSpan.Zero ? $"{w.Remaining.Short()} short" : $"{w.Remaining.Short()} over";
            return new TotalsRow($"{w.Monday:d MMM}   {difference}", w.Worked.Short(), Tag: w.Monday);
        }));
    }

    /// <summary>The parts that change every second.</summary>
    private void ShowRunningTime()
    {
        DateTime now = Tracker.WholeMinute(tracker.Now); // So every figure in the window agrees.
        if (running == null)
        {
            state.Text = "Not recording";
            stateDetail.Text = lastEnd is { } end && now - end < TimeSpan.FromHours(12) ? $"Last finished at {Clock(end)}, {(now - end).Short()} ago" : "";
            tray.Text = "Timed: not recording";
        }
        else
        {
            string time = (now - running.StartUtc).Short();
            string names = running.Projects.Count == 0 ? "No projects yet" : string.Join(", ", running.Projects.Select(p => p.DisplayName));
            state.Text = running.CountsTowardsHours ? $"Recording for {time}" : $"On a break for {time}";
            stateDetail.Text = $"Since {Clock(running.StartUtc)}. {names}";
            string text = $"{state.Text}: {names}";
            tray.Text = text.Length > 120 ? text[..119] + "…" : text;
        }

        DaySummary today = thisWeek.Days[WorkDay.Of(now, tracker.Zone).DayNumber - thisWeek.Monday.DayNumber is var i and >= 0 and < 7 ? i : 0];
        string finish = running is { CountsTowardsHours: true } && today.DayOff == null && today.Planned > today.Worked
            ? $".   Today's {today.Planned.Short()} will be done at {Clock(lastRefresh + (today.Planned - today.Worked))}"
            : "";
        weekPace.Text = Wording.Pace(thisWeek) + finish;

        var (message, problem) = StatusLine();
        status.Text = message;
        status.ForeColor = problem ? Theme.Error : Theme.InkSecondary;
    }

    private (string Text, bool Problem) StatusLine()
    {
        if (store.SaveError != null)
        {
            return ($"Couldn't save, still trying: {store.SaveError}", true);
        }
        if (backups.Error != null)
        {
            return ($"Couldn't back up: {backups.Error}", true);
        }
        if (sync.Failed)
        {
            return ($"Azure DevOps: {sync.Status}", true);
        }
        string noBackup = backupsOff ? "Backups are off. Choose a folder in Settings.   " : "";
        return (noBackup + (sync.Status == null ? "" : $"Azure DevOps: {sync.Status}"), false);
    }

    private void ShowSelection()
    {
        IReadOnlyList<Block> selection = timeline.Selection;
        var untagged = viewedBlocks.FindAll(b => b.Projects.Count == 0);
        selectionText.Text = selection switch
        {
            [] when untagged.Count > 0 => $"{untagged.Count} untagged {(untagged.Count == 1 ? "block" : "blocks")} this week, "
                + $"{TimeSpan.FromTicks(untagged.Sum(b => ((b.EndUtc ?? lastRefresh) - b.StartUtc).Ticks)).Short()} in total.",
            [] => "Click a block to change it, or drag across an empty space to add one. Hold Ctrl to pick several.",
            [var one] => TimelineControl.Describe(one, lastRefresh),
            _ => $"{selection.Count} blocks selected, {TimeSpan.FromTicks(selection.Sum(b => ((b.EndUtc ?? lastRefresh) - b.StartUtc).Ticks)).Short()} in total.",
        };
        tagButton.Visible = deleteButton.Visible = selection.Count > 0;
        editButton.Visible = cutButton.Visible = splitButton.Visible = selection.Count == 1;
        untaggedButton.Visible = selection.Count == 0 && untagged.Count > 0;

        DateOnly from = timeline.SelectedDay ?? viewedMonday;
        DateOnly to = timeline.SelectedDay ?? viewedMonday.AddDays(6);
        var totals = WeekSummary.ByProject(from, to, lastRefresh, viewedBlocks);
        projectTotals.SetRows(timeline.SelectedDay is { } day ? $"Projects on {day:dddd d MMMM}" : "Projects in this week",
            totals.OrderByDescending(t => t.Project?.CountsTowardsHours ?? true).Select(t => new TotalsRow(
                t.Project?.DisplayName ?? "Untagged", t.Time.Short(), t.Project == null ? Theme.UntaggedHatch : Theme.Of(t.Project))));
    }

    private void Tick()
    {
        DateTime now = tracker.Now;
        if (Tracker.WholeMinute(now) != lastRefresh)
        {
            tracker.Heartbeat();
            RefreshData();
        }
        ShowRunningTime();
        TimeSpan idleFor = IdleTime.Get();
        CheckIdle(now, idleFor);
        CheckForgottenStart(now, idleFor);
        BackUpIfDue();
        if (now - lastSync > WorkItemInterval)
        {
            SyncWorkItems();
        }
    }

    private async void SyncWorkItems()
    {
        lastSync = tracker.Now;
        await sync.Run();
        if (!IsDisposed)
        {
            ShowRunningTime();
        }
    }

    private void OnClockChanged(object? sender, EventArgs e)
    {
        TimeZoneInfo.ClearCachedData(); // Picks up a new time zone without a restart.
        if (IsHandleCreated)
        {
            BeginInvoke(RefreshData);
        }
    }

    // Recording

    private void StartAt(DateTime startUtc) => Do(() => tracker.Start(startUtc, []));

    private void StartBreak(Project project) => Do(() => tracker.Start(tracker.Now, [project.Id]));

    /// <summary>Picks up whatever was being worked on before the break.</summary>
    private void BackToWork(DateTime startUtc) => Do(() =>
    {
        DateOnly today = WorkDay.Of(startUtc, tracker.Zone);
        Block? before = tracker.BlocksBetween(today, today).LastOrDefault(b => b.CountsTowardsHours && b.EndUtc != null);
        tracker.Start(startUtc, before?.Projects.Select(p => p.Id) ?? []);
    });

    private void StopAt(DateTime endUtc) => FinishRunning(() => tracker.Stop(endUtc));

    /// <summary>Starts or stops at any time. Suggests the start of today's latest planned session if it hasn't been recorded.</summary>
    private void ChooseTime()
    {
        DateTime now = Tracker.WholeMinute(tracker.Now);
        if (running is { } block)
        {
            DateTime? stopAt = null;
            using (var form = new TimeForm(tracker, "Stop at", "Stop", now, at => stopAt = at > block.StartUtc
                ? at
                : throw new TrackerException($"This block only started at {Clock(block.StartUtc)}. Choose a later time.")))
            {
                form.ShowDialog(this);
            }
            if (stopAt is { } end)
            {
                StopAt(end);
            }
            return;
        }

        DateTime suggested = thisWeek.Days.SelectMany(d => d.Sessions).Select(s => s.StartUtc)
            .Where(s => s <= now && s >= (lastEnd ?? DateTime.MinValue) && WorkDay.Of(s, tracker.Zone) == WorkDay.Of(now, tracker.Zone))
            .DefaultIfEmpty(now).Max();
        ShowDialogAndDispose(new TimeForm(tracker, "Start from", "Start", suggested, at => tracker.Start(at, [])));
    }

    private void NewBlock() => FinishRunning(() => tracker.Start(tracker.Now, []));

    /// <summary>Ends the running block, then asks what it was if nobody's said yet.</summary>
    private void FinishRunning(Action finish)
    {
        Block? finished = running;
        if (Do(finish) && finished is { Projects.Count: 0 } && tracker.BlocksBetween(CurrentMonday, CurrentMonday.AddDays(6)).Find(b => b.Id == finished.Id) is { } block)
        {
            TagBlocks([block], "What was that?");
        }
    }

    // Changing blocks

    private void TagBlocks(IReadOnlyList<Block> blocks, string title = "Choose projects")
    {
        if (blocks.Count == 0)
        {
            return;
        }
        var shared = blocks.Select(b => b.Projects.Select(p => p.Id)).Aggregate((a, b) => a.Intersect(b)).ToList();
        using var form = new TagForm(tracker, title, shared, blocks is [var one] ? one.Note : null);
        if (form.ShowDialog(this) == DialogResult.OK)
        {
            Do(() => tracker.Tag([.. blocks.Select(b => b.Id)], [.. form.ProjectIds.Except(shared)], [.. shared.Except(form.ProjectIds)], form.Note));
        }
    }

    private void Edit(Block block) => ShowDialogAndDispose(new BlockForm(tracker, block));
    private void CutOut(Block block) => ShowDialogAndDispose(new CutForm(tracker, block));
    private void Split(Block block) => ShowDialogAndDispose(new SplitForm(tracker, block));

    private void AddBlock(TimeRange? range)
    {
        DateTime now = Tracker.WholeMinute(tracker.Now);
        range ??= new TimeRange(now.AddHours(-1), now);
        Edit(new Block { StartUtc = range.StartUtc, EndUtc = range.EndUtc, TimeZoneId = tracker.Zone.Id });
    }

    private void DeleteSelected()
    {
        var selection = timeline.Selection;
        string what = selection.Count == 1 ? "this block" : $"these {selection.Count} blocks";
        if (selection.Count > 0 && MessageBox.Show(this, $"Delete {what}? This can't be undone.", "Delete",
            MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) == DialogResult.OK)
        {
            Do(() => tracker.Delete([.. selection.Select(b => b.Id)]));
        }
    }

    private void SelectNextUntagged()
    {
        if (viewedBlocks.Find(b => b.Projects.Count == 0) is { } block)
        {
            timeline.Select(block.Id);
        }
    }

    private void ShowDialogAndDispose(Form form)
    {
        using (form)
        {
            form.ShowDialog(this);
        }
    }

    private void ViewWeek(DateOnly monday)
    {
        viewedMonday = monday;
        timeline.Select(null);
        RefreshData();
    }

    private void ShowBlockMenu(Point at)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Choose projects…", null, (_, _) => TagBlocks(timeline.Selection));
        if (timeline.Selection is [var block])
        {
            menu.Items.Add("Edit…", null, (_, _) => Edit(block));
            menu.Items.Add("Take time out…", null, (_, _) => CutOut(block));
            menu.Items.Add("Split…", null, (_, _) => Split(block));
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Delete", null, (_, _) => DeleteSelected());
        menu.Show(timeline, at);
    }

    private void ShowDayMenu(DaySummary day, Point at)
    {
        var menu = new ContextMenuStrip();
        if (day.DayOff != null)
        {
            menu.Items.Add("Not a day off", null, (_, _) => Do(() => tracker.SetDayOff(day.Day, false)));
        }
        else if (day.Planned > TimeSpan.Zero)
        {
            menu.Items.Add("Day off (8 hours less this week)", null, (_, _) => Do(() => tracker.SetDayOff(day.Day, true)));
        }
        else
        {
            menu.Items.Add(new ToolStripMenuItem("Nothing planned this day") { Enabled = false });
        }
        menu.Show(timeline, at);
    }

    // Time away

    private void CheckIdle(DateTime now, TimeSpan idleFor)
    {
        idle.Update(now, idleFor, idleThreshold);
        if (prompt != null && promptBlock != running?.Id)
        {
            prompt.Close(); // It was about something that's since been stopped or started another way.
            idle.Clear();
        }
        if (running == null)
        {
            idle.Clear();
            return;
        }
        if (idle.AwayFrom is not { } away)
        {
            return;
        }

        if (running.CountsTowardsHours)
        {
            string text = $"You've been away since {Clock(away)}, {((idle.BackAt ?? now) - away).Short()}. What were you doing?";
            if (prompt != null)
            {
                prompt.Message = text;
                return;
            }
            int id = running.Id;
            void TakeOut(int? projectId) => Do(() => tracker.CutOut(id, Tracker.WholeMinute(away), Tracker.WholeMinute(idle.BackAt ?? tracker.Now), projectId));
            Ask("Time away", text,
            [
                ("Working", () => { }),
                .. breaks.Select(b => (b.Name, (Action)(() => TakeOut(b.Id)))),
                ("Not working", () => TakeOut(null)),
                ($"Finished at {Clock(away)}", () => StopAt(away)),
            ]);
        }
        else if (idle.BackAt is { } back && prompt == null)
        {
            Ask("Welcome back", $"Are you back at work? You're still on a break that started at {Clock(running.StartUtc)}.",
            [
                ($"Yes, since {Clock(back)}", () => BackToWork(back)),
                ("Still on a break", () => { }),
            ]);
        }
    }

    private void Ask(string title, string text, (string, Action)[] answers)
    {
        prompt = new PromptForm(title, text, [.. answers.Select(a => (a.Item1, (Action)(() =>
        {
            a.Item2();
            idle.Clear();
        })))]);
        prompt.FormClosed += (_, _) => prompt = null;
        promptBlock = running?.Id;
        prompt.Show();
    }

    private void CheckForgottenStart(DateTime now, TimeSpan idleFor)
    {
        reminder.Update(now, idleFor);
        DateOnly day = WorkDay.Of(now, tracker.Zone);
        if (!remindToStart || running != null || prompt != null || thisWeek.Days.FirstOrDefault(d => d.Day == day) is not { } today
            || reminder.Check(now, idleFor, today, lastEnd) is not { } since)
        {
            return;
        }

        DateTime later = now.AddMinutes(30);
        Ask("Have you started?", "You're at your PC in your working hours, but Timed isn't recording. Are you working?",
        [
            ($"Yes, since {Clock(since)}", () => StartAt(since)),
            ("Yes, since…", () =>
            {
                reminder.StayQuietUntil(later); // In case they change their mind.
                ChooseTime();
            }),
            ("Ask in 30 minutes", () => reminder.StayQuietUntil(later)),
            ("Not today", () => reminder.StayQuietUntil(WorkDay.StartUtc(day.AddDays(1), tracker.Zone))),
        ]);
    }

    private async void BackUpIfDue() => await backups.RunIfDue();

    private void ApplyStartup()
    {
        if (usualFolder)
        {
            WindowsStartup.Set(tracker.Settings().OpenWithWindows);
        }
    }

    private void OpenSettings()
    {
        ShowDialogAndDispose(new SettingsForm(tracker, folder));
        ApplyStartup();
        backups.RunSoon();
        SyncWorkItems();
    }

    // Opening and closing

    /// <summary>Windows Forms always shows the main window. This keeps the first showing back when starting out of sight.</summary>
    protected override void SetVisibleCore(bool value)
    {
        if (startHidden && value)
        {
            startHidden = false;
            CreateHandle();
            value = false;
        }
        base.SetVisibleCore(value);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        string oldData = Path.Combine(folder, LegacyImport.FileName);
        if (store.IsNew && File.Exists(oldData))
        {
            ImportForm.Run(this, tracker, oldData);
        }

        if (interrupted is { } block)
        {
            interrupted = null;
            DateTime seen = Tracker.WholeMinute(block.LastSeenUtc ?? block.StartUtc);
            using var ask = new PromptForm("Still recording?",
                $"Timed closed while it was recording. It was last open at {TimeZoneInfo.ConvertTimeFromUtc(seen, tracker.Zone):HH:mm on dddd}.",
                ($"Stop at {Clock(seen)}", () => StopAt(seen)), ("Carry on recording", () => { }));
            ask.ShowDialog(this);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason is CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing)
        {
            tracker.Stop(tracker.Now);
            store.Save();
        }
        else if (!exiting && (running != null || remindToStart))
        {
            e.Cancel = true;
            Hide();
            if (!explainedTray)
            {
                explainedTray = true;
                tray.ShowBalloonTip(5000, "Timed is still open", "It's in the notification area. Click it to come back, or right-click it to exit.", ToolTipIcon.Info);
            }
        }
        if (!e.Cancel)
        {
            backups.RunBeforeClosing();
        }
        base.OnFormClosing(e);
    }

    private void Exit()
    {
        if (running != null)
        {
            if (MessageBox.Show("Stop recording and exit?", "Timed", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
            {
                return;
            }
            Do(() => tracker.Stop(tracker.Now));
        }
        exiting = true;
        Close();
    }

    public void ShowFromAnotherThread()
    {
        if (IsHandleCreated)
        {
            BeginInvoke(ShowWindow);
        }
    }

    private void ShowWindow()
    {
        Show();
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }
        Activate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SystemEvents.TimeChanged -= OnClockChanged;
            ticker.Dispose();
            tray.Dispose();
            tips.Dispose();
        }
        base.Dispose(disposing);
    }
}
