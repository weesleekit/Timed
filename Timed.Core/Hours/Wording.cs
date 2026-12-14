namespace Timed.Core.Hours;

/// <summary>How hours are put into words.</summary>
public static class Wording
{
    private static readonly TimeSpan CloseEnough = TimeSpan.FromMinutes(5);

    /// <summary>For example 5h 30m, 45m or 12h 00m. To the nearest minute, ignoring the sign.</summary>
    public static string Short(this TimeSpan time)
    {
        time = TimeSpan.FromMinutes(Math.Round(time.Duration().TotalMinutes));
        int hours = (int)time.TotalHours;
        return hours > 0 ? $"{hours}h {time.Minutes:00}m" : $"{time.Minutes}m";
    }

    public static string Pace(WeekSummary week) => week.AheadOfPattern switch
    {
        var ahead when ahead >= CloseEnough => $"▲ {ahead.Short()} ahead of your pattern",
        var behind when behind <= -CloseEnough => $"▼ {behind.Short()} behind your pattern",
        _ => "● On pattern",
    };

    /// <summary>What it takes to reach the contracted hours from here.</summary>
    public static string Outlook(WeekSummary week, bool weekIsOver)
    {
        if (week.Target == TimeSpan.Zero && week.Worked == TimeSpan.Zero)
        {
            return "Nothing to work this week.";
        }
        if (week.Remaining <= TimeSpan.Zero)
        {
            return $"{week.Target.Short()} reached, with {week.Remaining.Short()} over.";
        }
        if (weekIsOver)
        {
            return $"Finished {week.Remaining.Short()} short of {week.Target.Short()}.";
        }
        if (week.PlannedRemaining <= TimeSpan.Zero)
        {
            return $"{week.Remaining.Short()} still to find this week.";
        }

        string pattern = $"Keeping to your pattern gets you to {week.Projected.Short()}";
        return week.ExtraNeeded >= TimeSpan.FromMinutes(1)
            ? $"{pattern}. Find {week.ExtraNeeded.Short()} extra to reach {week.Target.Short()}."
            : $"{pattern}, enough for your {week.Target.Short()}.";
    }
}
