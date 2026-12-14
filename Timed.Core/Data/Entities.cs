namespace Timed.Core.Data;

/// <summary>
/// A stretch of time. Times are UTC; <see cref="TimeZoneId"/> is where it was recorded, so a day worked in
/// Brisbane still reads as that day after flying home.
/// </summary>
public class Block
{
    public int Id { get; set; }
    public DateTime StartUtc { get; set; }

    /// <summary>Null while the block is still running.</summary>
    public DateTime? EndUtc { get; set; }

    public required string TimeZoneId { get; set; }
    public string Note { get; set; } = "";

    /// <summary>Updated while the block runs, so a crash or power cut doesn't lose the end time.</summary>
    public DateTime? LastSeenUtc { get; set; }

    public List<Project> Projects { get; set; } = [];

    /// <summary>Untagged time counts. Time tagged only with breaks doesn't.</summary>
    public bool CountsTowardsHours => Projects.Count == 0 || Projects.Any(p => p.CountsTowardsHours);

    public TimeZoneInfo Zone => TimeZoneInfo.TryFindSystemTimeZoneById(TimeZoneId, out var zone) ? zone : TimeZoneInfo.Local;
}

/// <summary>Anything time can be tagged with: something typed in, or an Azure DevOps work item.</summary>
public class Project
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public bool CountsTowardsHours { get; set; } = true;
    public bool Hidden { get; set; }

    /// <summary>Index into the palette. Fixed when the project is created, so its colour never changes.</summary>
    public int ColourSlot { get; set; }

    /// <summary>The Azure DevOps id, or null for a project typed in by hand.</summary>
    public int? WorkItemId { get; set; }

    public List<Block> Blocks { get; set; } = [];

    public string DisplayName => WorkItemId is { } id ? $"#{id} {Name}" : Name;
    public override string ToString() => DisplayName;
}

/// <summary>A work item last seen in Azure DevOps. It becomes a <see cref="Project"/> the first time it's tagged.</summary>
public class WorkItem
{
    public int Id { get; set; }
    public required string Title { get; set; }
    public required string Type { get; set; }
    public required string State { get; set; }
}

/// <summary>One session in the normal working week, in local time.</summary>
public class PatternSession
{
    public int Id { get; set; }
    public DayOfWeek Day { get; set; }
    public TimeOnly Start { get; set; }
    public TimeOnly End { get; set; }
    public int UnpaidBreakMinutes { get; set; }
}

/// <summary>Leave or a bank holiday. Takes time off that week's target.</summary>
public class DayOff
{
    public DateOnly Date { get; set; }
    public const int StandardMinutes = 8 * 60;

    public int Minutes { get; set; } = StandardMinutes;
}

/// <summary>The single row of settings.</summary>
public class Settings
{
    public int Id { get; set; }
    public int ContractMinutesPerWeek { get; set; }
    public int IdleMinutes { get; set; }

    /// <summary>Ask about starting when the user is active in their pattern hours but not recording.</summary>
    public bool RemindToStart { get; set; } = true;
    public bool OpenWithWindows { get; set; } = true;

    /// <summary>Where the dated copies go, or empty for none.</summary>
    public string BackupFolder { get; set; } = "";

    public string DevOpsOrganisation { get; set; } = "";
    public string DevOpsProject { get; set; } = "";
    public string DevOpsWorkItemTypes { get; set; } = "";
    public bool DevOpsOnlyMine { get; set; }

    /// <summary>Encrypted for the current Windows user by the app. Never the token itself.</summary>
    public byte[]? DevOpsProtectedToken { get; set; }
}
