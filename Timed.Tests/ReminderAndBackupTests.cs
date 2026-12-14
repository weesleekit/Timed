using Timed.Core;
using Timed.Core.Data;

namespace Timed.Tests;

public sealed class ReminderAndBackupTests : IDisposable
{
    private static readonly DateOnly Monday = new(2026, 12, 14);
    private readonly TestApp app = new();
    private readonly StartReminder reminder = new();
    public void Dispose() => app.Dispose();

    /// <summary>Lets time pass a minute at a time, and returns what it asks at the end, as hours into Monday.</summary>
    private double? Pass(double fromHour, double toHour, bool active = true, DateTime? lastEnd = null)
    {
        DateTime? asks = null;
        for (int minute = (int)(fromHour * 60); minute <= (int)(toHour * 60); minute++)
        {
            DateTime now = app.Utc(14, 0).AddMinutes(minute);
            TimeSpan idle = active ? TimeSpan.Zero : TimeSpan.FromMinutes(minute - fromHour * 60);
            reminder.Update(now, idle);
            app.Local = TimeZoneInfo.ConvertTimeFromUtc(now, app.Zone);
            asks = reminder.Check(now, idle, app.Tracker.Week(Monday).Days[0], lastEnd);
        }
        return (asks - app.Utc(14, 0))?.TotalHours;
    }

    [Fact]
    public void Asks_a_few_minutes_into_the_session() // Monday is 10:00 to 16:00
    {
        Assert.Null(Pass(8.5, 10));
        Assert.Null(Pass(10, 10.05));
        Assert.Equal(10, Pass(10.05, 10.1));
    }

    [Fact]
    public void Arriving_late_offers_the_time_they_arrived()
    {
        Pass(10, 10.5, active: false);
        Assert.Null(Pass(10.75, 10.8));
        Assert.Equal(10.75, Pass(10.8, 11));
    }

    [Fact]
    public void Says_nothing_outside_planned_hours_or_while_away()
    {
        Pass(11, 11.1);
        Assert.Null(Pass(11.1, 12, active: false));
        Assert.Null(Pass(16, 18));
        Assert.Null(Pass(20, 22));
    }

    [Fact]
    public void Says_nothing_on_a_day_off()
    {
        app.Tracker.SetDayOff(Monday, true);
        Assert.Null(Pass(9.5, 12));
    }

    [Fact]
    public void Leaves_them_alone_after_stopping_and_when_told_to()
    {
        DateTime stopped = app.Utc(14, 12);
        Assert.Null(Pass(11, 12.2, lastEnd: stopped));
        Assert.Equal(12, Pass(12.2, 12.25, lastEnd: stopped));
        reminder.StayQuietUntil(app.Utc(14, 13));
        Assert.Null(Pass(12.25, 12.9, lastEnd: stopped));
        Assert.Equal(12, Pass(12.9, 13, lastEnd: stopped));
    }

    [Fact]
    public void Backups_are_dated_and_the_oldest_go()
    {
        string folder = Path.Combine(app.Folder, "backups");
        app.Tracker.CreateProject("Precious");
        for (int i = 0; i < 4; i++)
        {
            app.Store.BackUp(folder, Monday.AddDays(i), keep: 3);
        }
        File.WriteAllText(Path.Combine(folder, "Timed-notes.db"), "not ours");
        app.Store.BackUp(folder, Monday.AddDays(3), keep: 3);
        Assert.Equal(["Timed-2026-12-15.db", "Timed-2026-12-16.db", "Timed-2026-12-17.db", "Timed-notes.db"],
            Directory.GetFiles(folder).Select(Path.GetFileName).Order());

        // Restoring is just copying it back.
        string restored = Directory.CreateDirectory(Path.Combine(app.Folder, "restored")).FullName;
        File.Copy(Path.Combine(folder, "Timed-2026-12-17.db"), Path.Combine(restored, TimedStore.FileName));
        using var store = new TimedStore(restored);
        Assert.Contains("Precious", store.Read(db => db.Projects.Select(p => p.Name).ToList()));
    }
}
