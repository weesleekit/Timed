using Timed.Core.Data;
using Timed.Core.Hours;

namespace Timed.Tests;

public sealed class HoursTests : IDisposable
{
    private static readonly DateOnly Monday = new(2026, 12, 14);
    private readonly TestApp app = new();
    public void Dispose() => app.Dispose();

    private static TimeSpan H(double hours) => TimeSpan.FromHours(hours);

    [Theory]
    [InlineData("2026-12-14T18:59:00", "2026-12-14")] // 04:59 on the 15th in Brisbane
    [InlineData("2026-12-14T19:00:00", "2026-12-15")] // 05:00
    public void Working_day_starts_at_5am_local(string utc, string day) =>
        Assert.Equal(DateOnly.Parse(day), WorkDay.Of(DateTime.SpecifyKind(DateTime.Parse(utc), DateTimeKind.Utc), TestApp.Brisbane));

    [Theory]
    [InlineData(16, 11, 9, 16)] // 9:00 at 11:00 is this morning
    [InlineData(16, 9, 9, 16)] // Right now
    [InlineData(16, 0, 22, 15)] // 22:00 at midnight is last night
    public void A_typed_time_means_the_last_time_it_was_that(int day, int hour, int typed, int expectedDay) =>
        Assert.Equal(app.Utc(expectedDay, typed), WorkDay.MostRecent(new TimeOnly(typed, 0), app.Utc(day, hour), TestApp.Brisbane));

    [Fact]
    public void Time_is_split_where_it_crosses_5am()
    {
        var slices = WorkDay.Slice(app.Utc(15, 4), app.Utc(15, 7), TestApp.Brisbane).ToList();
        Assert.Equal([(new DateOnly(2026, 12, 14), H(1)), (new DateOnly(2026, 12, 15), H(2))], slices.Select(s => (s.Day, s.Duration)));
    }

    [Fact]
    public void Days_are_23_and_25_hours_when_uk_clocks_change()
    {
        TimeSpan Length(DateOnly day) => WorkDay.StartUtc(day.AddDays(1), TestApp.London) - WorkDay.StartUtc(day, TestApp.London);
        Assert.Equal(H(23), Length(new DateOnly(2026, 3, 28)));
        Assert.Equal(H(25), Length(new DateOnly(2026, 10, 24)));
    }

    [Fact]
    public void A_new_week_shows_the_whole_pattern_and_what_is_left_to_find()
    {
        app.Local = new DateTime(2026, 12, 14, 6, 0, 0);
        var week = app.Tracker.Week(Monday);
        Assert.Equal([5, 7, 4, 5, 6, 0, 0], week.Days.Select(d => d.Planned.TotalHours));
        Assert.Equal(H(27), week.Projected);
        Assert.Equal(H(3), week.ExtraNeeded);
        Assert.Equal(TimeSpan.Zero, week.AheadOfPattern);
    }

    [Fact]
    public void The_default_pattern_meets_the_default_contract()
    {
        var week = WeekSummary.Calculate(Monday, app.Utc(14, 6), TestApp.Brisbane,
            TimeSpan.FromMinutes(Defaults.Settings().ContractMinutesPerWeek), Defaults.Pattern(), [], []);
        Assert.Equal((H(37.5), H(0)), (week.Projected, week.ExtraNeeded));
    }

    [Fact]
    public void Progress_compares_with_the_pattern_so_far()
    {
        app.Local = new DateTime(2026, 12, 16, 6, 0, 0); // Wednesday, before work
        app.Worked(14, 10, 0, 5);
        app.Worked(14, 22, 0, 4); // Finishes at 2am on Tuesday, but it's Monday's work
        app.Worked(15, 10, 0, 2);

        var week = app.Tracker.Week(Monday);
        Assert.Equal([9, 2, 0, 0, 0, 0, 0], week.Days.Select(d => d.Worked.TotalHours));
        Assert.Equal(H(11 - 12), week.AheadOfPattern);
        Assert.Equal(H(11 + 15), week.Projected);
        Assert.Equal(H(4), week.ExtraNeeded);
        Assert.Equal(H(19), week.Remaining);
    }

    [Fact]
    public void Breaks_do_not_count_but_untagged_and_mixed_time_does()
    {
        var lunch = app.Tracker.Projects().Single(p => p.Name == Defaults.Lunch);
        var training = app.Tracker.Projects().Single(p => p.Name == "Training");
        app.Worked(14, 9, 0, 1);
        app.Worked(14, 10, 0, 1, lunch);
        app.Worked(14, 11, 0, 1, lunch, training);
        Assert.Equal(H(2), app.Tracker.Week(Monday).Worked);
    }

    [Fact]
    public void Day_off_takes_8_hours_off_the_target_and_is_not_expected()
    {
        app.Local = new DateTime(2026, 12, 18, 23, 0, 0);
        app.Tracker.SetDayOff(Monday, true);
        app.Tracker.SetDayOff(Monday, true); // Twice makes no difference
        app.Worked(15, 9, 0, 2);
        var week = app.Tracker.Week(Monday);
        Assert.Equal(H(22), week.Target);
        Assert.Equal(H(2), week.Worked);
        Assert.Equal(H(20), week.Remaining);
        Assert.Equal(H(-20), week.AheadOfPattern);

        app.Tracker.SetDayOff(Monday, false);
        Assert.Equal(H(30), app.Tracker.Week(Monday).Target);
    }

    [Fact]
    public void A_whole_week_off_leaves_nothing_to_work()
    {
        for (int i = 0; i < 5; i++)
        {
            app.Tracker.SetDayOff(Monday.AddDays(i), true);
        }
        var week = app.Tracker.Week(Monday);
        Assert.Equal((H(0), H(0), H(0)), (week.Target, week.Remaining, week.ExtraNeeded));
        Assert.Equal("Nothing to work this week.", Wording.Outlook(week, weekIsOver: false));
    }

    [Fact]
    public void Parallel_projects_share_the_time_equally()
    {
        var (a, b, c) = (app.Tracker.CreateProject("A"), app.Tracker.CreateProject("B"), app.Tracker.CreateProject("C"));
        app.Worked(14, 9, 0, 3, a, b, c);
        app.Worked(14, 13, 0, 1, a);
        app.Worked(14, 15, 0, 0.5);

        var totals = WeekSummary.ByProject(Monday, Monday, app.Tracker.Now, app.Tracker.BlocksBetween(Monday, Monday));
        Assert.Equal([("A", 2), ("B", 1), ("C", 1), ("Untagged", 0.5)],
            totals.Select(t => (t.Project?.Name ?? "Untagged", t.Time.TotalHours)));
    }

    [Fact]
    public void Days_worked_abroad_stay_put_after_flying_home()
    {
        app.Worked(14, 9, 0, 6); // Brisbane morning: Sunday night in the UK
        app.Zone = TestApp.London;
        Assert.Equal(H(6), app.Tracker.Week(Monday).Days[0].Worked);
    }

    [Fact]
    public void Running_block_counts_up_to_now()
    {
        app.Local = new DateTime(2026, 12, 14, 9, 0, 0);
        app.Tracker.Start(app.Tracker.Now, []);
        app.Local = app.Local.AddHours(2);
        Assert.Equal(H(2), app.Tracker.Week(Monday).Worked);
    }
}
