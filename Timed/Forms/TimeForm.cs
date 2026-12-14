using Timed.Core;
using Timed.Core.Hours;

namespace Timed.Forms;

/// <summary>Asks for a time of day, for starting or stopping at a moment that isn't in the menu.</summary>
internal class TimeForm : Dialog
{
    public TimeForm(Tracker tracker, string title, string button, DateTime suggestedUtc, Action<DateTime> use) : base(title)
    {
        var time = new DateTimePicker
        {
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "HH:mm",
            ShowUpDown = true,
            Width = 90,
            Value = TimeZoneInfo.ConvertTimeFromUtc(suggestedUtc, tracker.Zone),
            AccessibleName = title,
        };
        Label meaning = MakeLabel("", secondary: true);

        DateTime At() => WorkDay.MostRecent(new TimeOnly(time.Value.Hour, time.Value.Minute), tracker.Now, tracker.Zone);
        void ShowMeaning()
        {
            DateTime at = At();
            meaning.Text = $"{TimeZoneInfo.ConvertTimeFromUtc(at, tracker.Zone):dddd HH:mm}, {(tracker.Now - at).Short()} ago";
        }
        time.ValueChanged += (_, _) => ShowMeaning();

        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Body.Controls.Add(time);
        Body.Controls.Add(meaning);
        AddButton(button, () => CloseAfter(() => use(At())), accept: true);
        AddCancel();
        ShowMeaning();
        FinishLayout();
    }
}
