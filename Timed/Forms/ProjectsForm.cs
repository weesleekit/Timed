using Timed.Controls;
using Timed.Core;
using Timed.Core.Data;

namespace Timed.Forms;

/// <summary>Renames, merges and hides projects, and says which count towards hours.</summary>
internal class ProjectsForm : Dialog
{
    private readonly Tracker tracker;
    private readonly DataGridView grid = SettingsForm.MakeGrid();

    public ProjectsForm(Tracker tracker) : base("Projects")
    {
        this.tracker = tracker;
        ClientSize = new Size(640, 480);
        FormBorderStyle = FormBorderStyle.Sizable;

        grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = false;
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "", FillWeight = 5, ReadOnly = true });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Name", FillWeight = 58 });
        grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Counts towards hours", FillWeight = 25 });
        grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Hidden", FillWeight = 12 });

        Body.AutoSize = false;
        Body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Body.Controls.Add(grid);
        Body.Controls.Add(MakeLabel("Give a project the same name as another to merge them. Work item names come from Azure DevOps.", secondary: true));
        AddCancel("Close");

        grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (grid.CurrentCell is DataGridViewCheckBoxCell)
            {
                grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        Fill();
        grid.CellValueChanged += Grid_CellValueChanged;
        FinishLayout();
    }

    private void Fill()
    {
        grid.Rows.Clear();
        foreach (Project project in tracker.Projects())
        {
            DataGridViewRow row = grid.Rows[grid.Rows.Add("", project.DisplayName, project.CountsTowardsHours, project.Hidden)];
            row.Tag = project;
            row.Cells[0].Style.BackColor = row.Cells[0].Style.SelectionBackColor = Theme.Of(project);
            row.Cells[1].ReadOnly = project.WorkItemId != null;
        }
    }

    private void Grid_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || grid.Rows[e.RowIndex].Tag is not Project project)
        {
            return;
        }
        DataGridViewCellCollection cells = grid.Rows[e.RowIndex].Cells;
        bool isWorkItem = project.WorkItemId != null;
        string name = isWorkItem ? project.Name : (cells[1].Value as string ?? "").Trim();

        Project? other = isWorkItem ? null : tracker.Projects().Find(p =>
            p.Id != project.Id && p.WorkItemId == null && string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase));
        if (other == null || MessageBox.Show(this, $"There's already a project called {other.Name}. Merge {project.Name} into it? This can't be undone.",
            "Merge projects", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
        {
            Try(this, () => tracker.UpdateProject(project.Id, name, (bool)cells[2].Value!, (bool)cells[3].Value!));
        }

        // The grid doesn't allow its rows to be rebuilt while it's still finishing this edit.
        BeginInvoke(() =>
        {
            int top = grid.FirstDisplayedScrollingRowIndex;
            grid.CellValueChanged -= Grid_CellValueChanged;
            Fill();
            grid.CellValueChanged += Grid_CellValueChanged;
            if (top >= 0 && top < grid.RowCount)
            {
                grid.FirstDisplayedScrollingRowIndex = top;
            }
        });
    }
}
