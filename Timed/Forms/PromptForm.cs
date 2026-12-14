using System.ComponentModel;

namespace Timed.Forms;

/// <summary>A question that stays on top without taking the keyboard, so it can't be answered by accident mid-sentence.</summary>
internal class PromptForm : Dialog
{
    private readonly Label message = MakeLabel("");

    protected override bool ShowWithoutActivation => true;

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Message
    {
        get => message.Text;
        set => message.Text = value;
    }

    public PromptForm(string title, string text, params (string Text, Action Click)[] answers) : base(title)
    {
        TopMost = true;
        ControlBox = false;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        message.Font = new Font(Font.FontFamily, 11);
        message.MaximumSize = new Size(480, 0);
        Message = text;
        Body.Controls.Add(message);

        foreach (var (answer, click) in answers.Reverse())
        {
            AddButton(answer, () =>
            {
                Close();
                click();
            });
        }
        FinishLayout();
    }
}
