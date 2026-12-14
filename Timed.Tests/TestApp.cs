using Timed.Core;
using Timed.Core.Data;

namespace Timed.Tests;

/// <summary>A tracker on a throwaway folder, with a clock the test controls.</summary>
public sealed class TestApp : TimeProvider, IDisposable
{
    public static readonly TimeZoneInfo Brisbane = TimeZoneInfo.FindSystemTimeZoneById("E. Australia Standard Time");
    public static readonly TimeZoneInfo London = TimeZoneInfo.FindSystemTimeZoneById("GMT Standard Time");

    public string Folder { get; } = Directory.CreateTempSubdirectory("timed-test").FullName;
    public TimedStore Store { get; private set; }
    public Tracker Tracker { get; private set; }
    public TimeZoneInfo Zone { get; set; } = Brisbane;
    public DateTime Local { get; set; } = new(2026, 12, 16, 12, 0, 0); // A Wednesday

    public override TimeZoneInfo LocalTimeZone => Zone;
    public override DateTimeOffset GetUtcNow() => TimeZoneInfo.ConvertTimeToUtc(Local, Zone);

    public TestApp()
    {
        Store = new TimedStore(Folder);
        Tracker = new Tracker(Store, this);

        // 27 hours planned out of 30, with an evening and days of different lengths.
        Settings settings = Tracker.Settings();
        settings.ContractMinutesPerWeek = 30 * 60;
        Tracker.SaveSettings(settings,
        [
            Session(DayOfWeek.Monday, 10, 16, 60),
            Session(DayOfWeek.Tuesday, 10, 16, 60),
            Session(DayOfWeek.Tuesday, 18, 20, 0),
            Session(DayOfWeek.Wednesday, 10, 14, 0),
            Session(DayOfWeek.Thursday, 10, 16, 60),
            Session(DayOfWeek.Friday, 10, 17, 60),
        ]);
    }

    private static PatternSession Session(DayOfWeek day, int start, int end, int unpaid) =>
        new() { Day = day, Start = new TimeOnly(start, 0), End = new TimeOnly(end, 0), UnpaidBreakMinutes = unpaid };

    public DateTime Utc(int day, int hour, int minute = 0) =>
        TimeZoneInfo.ConvertTimeToUtc(new DateTime(2026, 12, day, hour, minute, 0), Zone);

    public void Worked(int day, int hour, int minute, double hours, params Project[] projects) =>
        Tracker.Add(Utc(day, hour, minute), Utc(day, hour, minute).AddHours(hours), "", projects.Select(p => p.Id));

    public void Reopen()
    {
        Store.Dispose();
        Store = new TimedStore(Folder);
        Tracker = new Tracker(Store, this);
    }

    public void Dispose()
    {
        Store.Dispose();
        Directory.Delete(Folder, recursive: true);
    }
}
