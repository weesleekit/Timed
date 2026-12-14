namespace Timed.Core.Data;

/// <summary>What a brand new database starts with. All of it can be changed in the app.</summary>
public static class Defaults
{
    public const string Lunch = "Lunch";
    public const string Break = "Break";

    public static Settings Settings() => new()
    {
        ContractMinutesPerWeek = 37 * 60 + 30,
        IdleMinutes = 3,
        DevOpsWorkItemTypes = "User Story, Bug",
        DevOpsOnlyMine = true,
    };

    /// <summary>Nine to five, Monday to Friday, with half an hour for lunch.</summary>
    public static List<PatternSession> Pattern() =>
        [.. Enumerable.Range((int)DayOfWeek.Monday, 5).Select(day => new PatternSession
        {
            Day = (DayOfWeek)day,
            Start = new TimeOnly(9, 0),
            End = new TimeOnly(17, 0),
            UnpaidBreakMinutes = 30,
        })];

    public static List<Project> Projects() =>
    [
        new() { Name = Lunch, CountsTowardsHours = false },
        new() { Name = Break, CountsTowardsHours = false },
        new() { Name = "Indirect", ColourSlot = 0 },
        new() { Name = "Training", ColourSlot = 1 },
    ];
}
