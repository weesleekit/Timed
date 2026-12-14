using Timed.Core;
using Timed.Core.Hours;

namespace Timed.Tests;

public class IdleAndWordingTests
{
    private static readonly DateTime Noon = new(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
    private readonly IdleWatcher idle = new();

    private void At(double minute, double idleMinutes) =>
        idle.Update(Noon.AddMinutes(minute), TimeSpan.FromMinutes(idleMinutes), TimeSpan.FromMinutes(3));

    private (double?, double?) Gap => ((idle.AwayFrom - Noon)?.TotalMinutes, (idle.BackAt - Noon)?.TotalMinutes);

    [Fact]
    public void Short_pauses_are_ignored()
    {
        At(0, 0); At(2, 2); At(2.5, 0); At(5, 2.5);
        Assert.Equal((null, null), Gap);
    }

    [Fact]
    public void Being_away_is_timed_from_the_last_activity_to_the_first()
    {
        At(0, 0); At(3, 3);
        Assert.Equal((0, null), Gap);
        At(20, 20); At(21, 0); At(22, 0);
        Assert.Equal((0, 21), Gap);
        At(26, 4); // Left again without answering
        Assert.Equal((0, null), Gap);
        At(30, 0);
        Assert.Equal((0, 30), Gap);
        idle.Clear(); At(31, 0);
        Assert.Equal((null, null), Gap);
    }

    [Fact]
    public void Sleep_is_noticed_even_when_waking_resets_the_idle_time()
    {
        At(0, 0); At(480, 0);
        Assert.Equal((0, 480), Gap);
    }

    private static WeekSummary Week(double worked, double plannedByNow, double plannedRemaining) => new(
        new DateOnly(2026, 12, 14), TimeSpan.FromHours(30),
        [new DaySummary(new DateOnly(2026, 12, 14), TimeSpan.FromHours(worked), default, null, [])],
        TimeSpan.FromHours(plannedByNow), TimeSpan.FromHours(plannedRemaining));

    [Theory]
    [InlineData(12, 12, 15, false, "● On pattern", "Keeping to your pattern gets you to 27h 00m. Find 3h 00m extra to reach 30h 00m.")]
    [InlineData(15, 12, 15, false, "▲ 3h 00m ahead of your pattern", "Keeping to your pattern gets you to 30h 00m, enough for your 30h 00m.")]
    [InlineData(26, 27, 0, false, "▼ 1h 00m behind your pattern", "4h 00m still to find this week.")]
    [InlineData(30.5, 27, 0, false, "▲ 3h 30m ahead of your pattern", "30h 00m reached, with 30m over.")]
    [InlineData(29.5, 27, 0, true, "▲ 2h 30m ahead of your pattern", "Finished 30m short of 30h 00m.")]
    public void Week_is_described(double worked, double byNow, double remaining, bool over, string pace, string outlook)
    {
        var week = Week(worked, byNow, remaining);
        Assert.Equal(pace, Wording.Pace(week));
        Assert.Equal(outlook, Wording.Outlook(week, over));
    }
}
