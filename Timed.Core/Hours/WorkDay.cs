namespace Timed.Core.Hours;

/// <summary>The part of a block that falls in one working day.</summary>
public readonly record struct DaySlice(DateOnly Day, DateTime StartUtc, DateTime EndUtc)
{
    public TimeSpan Duration => EndUtc - StartUtc;
}

/// <summary>A working day runs from 5am to 5am local time, so late nights belong to the day before.</summary>
public static class WorkDay
{
    public const int StartHour = 5;

    public static DateOnly Of(DateTime utc, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, zone).AddHours(-StartHour));

    public static DateTime StartUtc(DateOnly day, TimeZoneInfo zone) =>
        ToUtc(day.ToDateTime(new TimeOnly(StartHour, 0)), zone);

    /// <summary>When the clocks skip over a local time, uses the moment they moved to.</summary>
    public static DateTime ToUtc(DateTime local, TimeZoneInfo zone)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(30);
        }
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    public static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>The last time a clock here showed this time. Just after midnight, 22:00 means yesterday evening.</summary>
    public static DateTime MostRecent(TimeOnly time, DateTime nowUtc, TimeZoneInfo zone)
    {
        DateOnly today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(nowUtc, zone));
        DateTime utc = ToUtc(today.ToDateTime(time), zone);
        return utc <= nowUtc ? utc : ToUtc(today.AddDays(-1).ToDateTime(time), zone);
    }

    /// <summary>Splits a stretch of time wherever it crosses 5am.</summary>
    public static IEnumerable<DaySlice> Slice(DateTime startUtc, DateTime endUtc, TimeZoneInfo zone)
    {
        while (startUtc < endUtc)
        {
            DateOnly day = Of(startUtc, zone);
            DateTime nextDay = StartUtc(day.AddDays(1), zone);
            DateTime end = nextDay < endUtc ? nextDay : endUtc;
            yield return new DaySlice(day, startUtc, end);
            startUtc = end;
        }
    }
}
