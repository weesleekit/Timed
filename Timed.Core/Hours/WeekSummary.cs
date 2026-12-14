using Timed.Core.Data;

namespace Timed.Core.Hours;

/// <summary>A planned session on a real date.</summary>
public record PlannedSession(DateTime StartUtc, DateTime EndUtc, TimeSpan Paid)
{
    /// <summary>
    /// The pattern says how long the unpaid break is, not when, so it's spread evenly over the session. Whole minutes,
    /// so the figures on screen add up.
    /// </summary>
    public TimeSpan PaidBy(DateTime utc)
    {
        if (utc <= StartUtc)
        {
            return TimeSpan.Zero;
        }
        return utc >= EndUtc ? Paid : TimeSpan.FromMinutes(Math.Round(Paid.TotalMinutes * ((utc - StartUtc) / (EndUtc - StartUtc))));
    }
}

public record DaySummary(DateOnly Day, TimeSpan Worked, TimeSpan Planned, TimeSpan? DayOff, IReadOnlyList<PlannedSession> Sessions);

public record ProjectTotal(Project? Project, TimeSpan Time);

/// <param name="Target">The contracted hours, less any days off.</param>
public record WeekSummary(
    DateOnly Monday,
    TimeSpan Target,
    IReadOnlyList<DaySummary> Days,
    TimeSpan PlannedByNow,
    TimeSpan PlannedRemaining)
{
    public TimeSpan Worked => Sum(Days.Select(d => d.Worked));
    public TimeSpan Remaining => Target - Worked;

    /// <summary>Positive when ahead of where the working pattern says this week should be by now.</summary>
    public TimeSpan AheadOfPattern => Worked - PlannedByNow;

    /// <summary>Where the week ends up if the rest of the pattern is worked and nothing else.</summary>
    public TimeSpan Projected => Worked + PlannedRemaining;

    /// <summary>Extra time to find on top of the pattern. Negative when there's some to spare.</summary>
    public TimeSpan ExtraNeeded => Target - Projected;

    public static WeekSummary Calculate(DateOnly monday, DateTime nowUtc, TimeZoneInfo zone, TimeSpan contract,
        IReadOnlyCollection<PatternSession> pattern, IReadOnlyCollection<DayOff> daysOff, IReadOnlyCollection<Block> blocks)
    {
        var worked = blocks
            .Where(b => b.CountsTowardsHours)
            .SelectMany(b => WorkDay.Slice(b.StartUtc, b.EndUtc ?? nowUtc, b.Zone))
            .ToLookup(s => s.Day);

        var days = new List<DaySummary>();
        TimeSpan plannedByNow = TimeSpan.Zero;
        TimeSpan plannedRemaining = TimeSpan.Zero;

        for (int i = 0; i < 7; i++)
        {
            DateOnly date = monday.AddDays(i);
            DayOff? dayOff = daysOff.FirstOrDefault(d => d.Date == date);
            var sessions = Sessions(date, zone, pattern);
            TimeSpan planned = Sum(sessions.Select(s => s.Paid));

            if (dayOff == null)
            {
                TimeSpan byNow = Sum(sessions.Select(s => s.PaidBy(nowUtc)));
                plannedByNow += byNow;
                plannedRemaining += planned - byNow;
            }

            days.Add(new DaySummary(date, Covered(worked[date]), planned,
                dayOff == null ? null : TimeSpan.FromMinutes(dayOff.Minutes), sessions));
        }

        // Five days off add up to more than the contract, and a target can't be negative.
        TimeSpan target = contract - Sum(days.Select(d => d.DayOff ?? TimeSpan.Zero));
        return new WeekSummary(monday, target > TimeSpan.Zero ? target : TimeSpan.Zero, days, plannedByNow, plannedRemaining);
    }

    public static List<PlannedSession> Sessions(DateOnly date, TimeZoneInfo zone, IEnumerable<PatternSession> pattern) =>
        [.. pattern.Where(p => p.Day == date.DayOfWeek).OrderBy(p => p.Start).Select(p =>
        {
            DateTime start = WorkDay.ToUtc(date.ToDateTime(p.Start), zone);
            DateTime end = WorkDay.ToUtc(date.AddDays(p.End <= p.Start ? 1 : 0).ToDateTime(p.End), zone);
            return new PlannedSession(start, end, end - start - TimeSpan.FromMinutes(p.UnpaidBreakMinutes));
        })];

    /// <summary>
    /// Time per project between two days, inclusive. A block with several projects is shared equally between them,
    /// so the totals add up to real time. Untagged time comes back with a null project.
    /// </summary>
    public static List<ProjectTotal> ByProject(DateOnly from, DateOnly to, DateTime nowUtc, IEnumerable<Block> blocks)
    {
        var totals = new Dictionary<int, ProjectTotal>();
        foreach (Block block in blocks)
        {
            TimeSpan time = Sum(WorkDay.Slice(block.StartUtc, block.EndUtc ?? nowUtc, block.Zone)
                .Where(s => s.Day >= from && s.Day <= to)
                .Select(s => s.Duration));
            if (time == TimeSpan.Zero)
            {
                continue;
            }

            IReadOnlyList<Project?> projects = block.Projects.Count == 0 ? new Project?[] { null } : block.Projects;
            foreach (Project? project in projects)
            {
                int key = project?.Id ?? 0;
                TimeSpan soFar = totals.TryGetValue(key, out var existing) ? existing.Time : TimeSpan.Zero;
                totals[key] = new ProjectTotal(project, soFar + time / projects.Count);
            }
        }
        return [.. totals.Values.OrderByDescending(t => t.Time)];
    }

    /// <summary>Total time covered, counting any overlap once. Imported history may overlap.</summary>
    private static TimeSpan Covered(IEnumerable<DaySlice> slices)
    {
        TimeSpan total = TimeSpan.Zero;
        DateTime coveredTo = DateTime.MinValue;
        foreach (DaySlice slice in slices.OrderBy(s => s.StartUtc))
        {
            DateTime start = slice.StartUtc > coveredTo ? slice.StartUtc : coveredTo;
            if (slice.EndUtc > start)
            {
                total += slice.EndUtc - start;
                coveredTo = slice.EndUtc;
            }
        }
        return total;
    }

    private static TimeSpan Sum(IEnumerable<TimeSpan> times) => times.Aggregate(TimeSpan.Zero, (a, b) => a + b);
}
