using Timed.Controls;
using Timed.Core;

namespace Timed.Forms;

/// <summary>Shared look for the pop-up windows: one column of content with buttons along the bottom.</summary>
internal class Dialog : Form
{
    protected TableLayoutPanel Body { get; } = new()
    {
        Dock = DockStyle.Fill,
        ColumnCount = 1,
        Padding = new Padding(14, 12, 14, 4),
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
    };

    protected FlowLayoutPanel Buttons { get; } = new()
    {
        Dock = DockStyle.Bottom,
        FlowDirection = FlowDirection.RightToLeft,
        WrapContents = false,
        AutoSize = true,
        Padding = new Padding(10, 6, 10, 10),
    };

    protected Dialog(string title)
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = title;
        Icon = Theme.AppIcon;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false;
        ShowInTaskbar = false;
        Body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(Body);
        Controls.Add(Buttons);
    }

    /// <summary>Call at the end of the constructor, once every control is in place.</summary>
    protected void FinishLayout()
    {
        ResumeLayout(false);
        PerformLayout();
    }

    /// <summary>A window that sizes itself only looks at the body, so tell the body how wide the buttons are.</summary>
    protected override void OnLoad(EventArgs e)
    {
        if (AutoSize)
        {
            Body.MinimumSize = new Size(Buttons.GetPreferredSize(Size.Empty).Width, 0);
        }
        base.OnLoad(e);
    }

    protected Button AddButton(string text, Action click, bool accept = false)
    {
        Button button = MakeButton(text, click);
        Buttons.Controls.Add(button);
        if (accept)
        {
            AcceptButton = button;
        }
        return button;
    }

    protected void AddCancel(string text = "Cancel") => CancelButton = AddButton(text, () => DialogResult = DialogResult.Cancel);

    /// <summary>Runs an action and closes if it worked. If it's refused, says why and stays open.</summary>
    protected void CloseAfter(Action action)
    {
        if (Try(this, action))
        {
            DialogResult = DialogResult.OK;
        }
    }

    public static bool Try(IWin32Window owner, Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (TrackerException ex)
        {
            MessageBox.Show(owner, ex.Message, "Timed", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }
    }

    public static Button MakeButton(string text, Action click)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(8, 3, 8, 3),
            Margin = new Padding(3),
            MinimumSize = new Size(76, 30),
        };
        button.Click += (_, _) => click();
        return button;
    }

    public static Label MakeLabel(string text, bool secondary = false) => new()
    {
        Text = text,
        AutoSize = true,
        UseMnemonic = false,
        ForeColor = secondary ? Theme.InkSecondary : Theme.Ink,
        Margin = new Padding(3, 6, 3, 3),
    };

    public static DateTimePicker MakeTimePicker(DateTime value) => new()
    {
        Format = DateTimePickerFormat.Custom,
        CustomFormat = "ddd d MMM yyyy   HH:mm",
        Value = value,
        Width = 210,
    };
}
