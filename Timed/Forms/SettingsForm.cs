using System.Diagnostics;
using Timed.Controls;
using Timed.Core;
using Timed.Core.Data;
using Timed.Core.Hours;

namespace Timed.Forms;

internal class SettingsForm : Dialog
{
    private const string TokenHint = "Needs the Work Items (Read) scope";

    private static readonly DayOfWeek[] WeekDays = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday,
        DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    private readonly Tracker tracker;
    private readonly Settings settings;
    private readonly DataGridView pattern = MakeGrid();
    private readonly Label patternTotal = MakeLabel("", secondary: true);
    private readonly NumericUpDown contract = new() { DecimalPlaces = 2, Increment = 0.25m, Maximum = 168, Width = 80 };
    private readonly NumericUpDown idle = new() { Minimum = 1, Maximum = 120, Width = 80 };
    private readonly TextBox organisation = new() { Width = 300, PlaceholderText = "The name after dev.azure.com/" };
    private readonly TextBox project = new() { Width = 300, PlaceholderText = "Blank for all projects" };
    private readonly TextBox types = new() { Width = 300 };
    private readonly CheckBox onlyMine = new() { Text = "Only items assigned to me", AutoSize = true };
    private readonly TextBox token = new() { Width = 300, UseSystemPasswordChar = true };
    private readonly CheckBox remind = new() { Text = "Ask if I've forgotten to press Start", AutoSize = true };
    private readonly CheckBox openWithWindows = new() { Text = "Open Timed when Windows starts", AutoSize = true };
    private readonly TextBox backupFolder = new() { Width = 300, PlaceholderText = "None chosen, so backups are off" };
    private readonly Label testResult = MakeLabel("", secondary: true);

    public SettingsForm(Tracker tracker, string folder) : base("Settings")
    {
        this.tracker = tracker;
        settings = tracker.Settings();

        contract.Value = settings.ContractMinutesPerWeek / 60m;
        idle.Value = settings.IdleMinutes;
        remind.Checked = settings.RemindToStart;
        openWithWindows.Checked = settings.OpenWithWindows;
        backupFolder.Text = settings.BackupFolder;
        organisation.Text = settings.DevOpsOrganisation;
        project.Text = settings.DevOpsProject;
        types.Text = settings.DevOpsWorkItemTypes;
        onlyMine.Checked = settings.DevOpsOnlyMine;
        token.PlaceholderText = settings.DevOpsProtectedToken == null ? TokenHint : "Saved. Type here to replace it";
        testResult.MaximumSize = new Size(480, 0);

        pattern.Dock = DockStyle.None;
        pattern.Size = new Size(470, 240);
        pattern.Columns.Add(new DataGridViewComboBoxColumn { HeaderText = "Day", DataSource = WeekDays, ValueType = typeof(DayOfWeek), FlatStyle = FlatStyle.Flat });
        pattern.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Start" });
        pattern.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "End" });
        pattern.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Unpaid break (minutes)" });
        foreach (PatternSession s in tracker.Pattern().OrderBy(s => Array.IndexOf(WeekDays, s.Day)).ThenBy(s => s.Start))
        {
            pattern.Rows.Add(s.Day, $"{s.Start:HH:mm}", $"{s.End:HH:mm}", $"{s.UnpaidBreakMinutes}");
        }
        pattern.CellValueChanged += (_, _) => ShowPatternTotal();
        pattern.RowsRemoved += (_, _) => ShowPatternTotal();
        pattern.DataError += (_, e) => e.ThrowException = false;

        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        // Two columns, so it fits on a laptop with the display scaled up.
        TableLayoutPanel left = Column();
        TableLayoutPanel right = Column();
        var columns = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = Padding.Empty };
        columns.Controls.Add(left, 0, 0);
        columns.Controls.Add(right, 1, 0);
        Body.Controls.Add(columns);

        AddSection(left, "Hours", Grid(("Contracted hours a week", contract), ("Ask after idle minutes", idle)));
        AddSection(left, "Working pattern", pattern, patternTotal);
        AddSection(right, "Reminders", remind, openWithWindows);
        AddSection(right, "Daily backup", Grid(("Folder", backupFolder), ("", MakeButton("Choose folder…", ChooseBackupFolder))),
            MakeLabel("Keeps one copy a day for the last 30 days.", secondary: true));
        AddSection(right, "Azure DevOps work items", Grid(("Organisation", organisation), ("Project", project), ("Work item types", types),
            ("", onlyMine), ("Personal access token", token), ("", TokenButtons())), testResult);

        AddButton("Save", () => CloseAfter(Save), accept: true);
        AddCancel();
        AddButton("Import old data…", () => ChooseImport(folder));
        AddButton("Open data folder", () => Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose());
        AddButton("Privacy", ShowPrivacy);
        ShowPatternTotal();
        FinishLayout();
    }

    private static TableLayoutPanel Column() => new() { ColumnCount = 1, AutoSize = true, Margin = new Padding(0, 0, 18, 0) };

    private void AddSection(TableLayoutPanel column, string title, params Control[] controls)
    {
        column.Controls.Add(new Label
        {
            Text = title,
            AutoSize = true,
            Font = new Font(Font, FontStyle.Bold),
            Margin = new Padding(0, 10, 3, 3),
        });
        column.Controls.AddRange(controls);
    }

    private void ChooseBackupFolder()
    {
        using var picker = new FolderBrowserDialog
        {
            Description = "Choose where to keep backups",
            UseDescriptionForTitle = true,
            InitialDirectory = backupFolder.Text != "" ? backupFolder.Text : Environment.GetEnvironmentVariable("OneDrive") ?? "",
        };
        if (picker.ShowDialog(this) == DialogResult.OK)
        {
            backupFolder.Text = picker.SelectedPath;
        }
    }

    private static TableLayoutPanel Grid(params (string Label, Control Control)[] rows)
    {
        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = Padding.Empty };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        foreach (var (label, control) in rows)
        {
            grid.Controls.AddRange([MakeLabel(label), control]);
        }
        return grid;
    }

    private FlowLayoutPanel TokenButtons()
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        row.Controls.Add(MakeButton("Test", async () => await Test()));
        row.Controls.Add(MakeButton("Forget token", () =>
        {
            settings.DevOpsProtectedToken = null;
            token.Clear();
            token.PlaceholderText = TokenHint;
            testResult.Text = "The token will be removed when you save.";
        }));
        return row;
    }

    private async Task Test()
    {
        Gather();
        if (settings.DevOpsOrganisation == "" || TokenProtector.Unprotect(settings.DevOpsProtectedToken) is not { } plain)
        {
            testResult.Text = "Needs an organisation and a token.";
            return;
        }
        testResult.Text = "Checking…";
        try
        {
            testResult.Text = $"Found {(await WorkItemSync.Fetch(settings, plain)).Count} open items.";
        }
        catch (TrackerException ex)
        {
            testResult.Text = ex.Message;
        }
    }

    private void Gather()
    {
        settings.ContractMinutesPerWeek = (int)Math.Round(contract.Value * 60);
        settings.IdleMinutes = (int)idle.Value;
        settings.RemindToStart = remind.Checked;
        settings.OpenWithWindows = openWithWindows.Checked;
        settings.BackupFolder = backupFolder.Text.Trim();
        settings.DevOpsOrganisation = organisation.Text.Trim().Replace("https://dev.azure.com/", "", StringComparison.OrdinalIgnoreCase).Trim('/');
        settings.DevOpsProject = project.Text.Trim();
        settings.DevOpsWorkItemTypes = types.Text.Trim();
        settings.DevOpsOnlyMine = onlyMine.Checked;
        if (token.Text.Trim() is { Length: > 0 } plain)
        {
            settings.DevOpsProtectedToken = TokenProtector.Protect(plain);
        }
    }

    private void Save()
    {
        pattern.EndEdit();
        var sessions = ReadPattern();
        Gather();
        if (settings.BackupFolder != "" && !Directory.Exists(settings.BackupFolder))
        {
            throw new TrackerException("That backup folder doesn't exist. Choose another, or clear it to turn backups off.");
        }
        tracker.SaveSettings(settings, sessions);
    }

    private List<PatternSession> ReadPattern()
    {
        var sessions = new List<PatternSession>();
        foreach (DataGridViewRow row in pattern.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }
            string Cell(int i) => row.Cells[i].Value?.ToString()?.Trim() ?? "";
            if (row.Cells[0].Value is not DayOfWeek day || !TimeOnly.TryParse(Cell(1), out var start) || !TimeOnly.TryParse(Cell(2), out var end))
            {
                throw new TrackerException($"Row {row.Index + 1} of the pattern needs a day, a start and an end, such as 09:00.");
            }
            int unpaid = 0;
            bool valid = Cell(3) == "" || int.TryParse(Cell(3), out unpaid);
            if (!valid || unpaid < 0 || unpaid >= (end - start).TotalMinutes)
            {
                throw new TrackerException($"The unpaid break in row {row.Index + 1} needs to be in minutes, and shorter than the session.");
            }
            sessions.Add(new PatternSession { Day = day, Start = start, End = end, UnpaidBreakMinutes = unpaid });
        }
        return sessions;
    }

    private void ShowPatternTotal()
    {
        try
        {
            var total = TimeSpan.FromMinutes(ReadPattern().Sum(s => (s.End - s.Start).TotalMinutes - s.UnpaidBreakMinutes));
            patternTotal.Text = $"{total.Short()} a week";
        }
        catch (TrackerException ex)
        {
            patternTotal.Text = ex.Message;
        }
    }

    private void ChooseImport(string folder)
    {
        using var picker = new OpenFileDialog
        {
            Title = $"Choose the old {LegacyImport.FileName}",
            Filter = $"Timed data ({LegacyImport.FileName})|{LegacyImport.FileName}|Text files (*.txt)|*.txt",
            InitialDirectory = folder,
        };
        if (picker.ShowDialog(this) == DialogResult.OK)
        {
            ImportForm.Run(this, tracker, picker.FileName);
        }
    }

    private void ShowPrivacy() => MessageBox.Show(this, $"""
        Everything you record stays on this PC, in a SQLite database called {TimedStore.FileName}. Use Open data folder to see it. If you choose a backup folder, copies go there too.

        Timed only uses the network if you set up Azure DevOps here. It then asks dev.azure.com for your open work items. It never sends your hours, projects or notes, and never changes anything there. Your access token is encrypted so only your Windows account on this PC can read it.

        It asks Windows how long it's been since you last used the keyboard or mouse, so it can ask about time away. It can't see what you typed or clicked.
        """, "Privacy", MessageBoxButtons.OK, MessageBoxIcon.Information);

    public static DataGridView MakeGrid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            RowHeadersVisible = false,
            AllowUserToResizeRows = false,
            BorderStyle = BorderStyle.FixedSingle,
            BackgroundColor = Theme.Surface,
            GridColor = Theme.Grid,
            EnableHeadersVisualStyles = false,
            EditMode = DataGridViewEditMode.EditOnEnter,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
        };
        foreach (DataGridViewCellStyle style in new[] { grid.DefaultCellStyle, grid.ColumnHeadersDefaultCellStyle })
        {
            (style.BackColor, style.ForeColor) = (Theme.Surface, Theme.Ink);
            (style.SelectionBackColor, style.SelectionForeColor) = (Theme.AccentTrack, Theme.Ink);
        }
        return grid;
    }
}
