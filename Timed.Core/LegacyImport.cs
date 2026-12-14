using System.Text.Json;

namespace Timed.Core;

public record LegacyActivity(string Project, string Task, DateTime StartUtc, DateTime EndUtc);

/// <summary>Reads UserData.txt, the JSON file the old version kept everything in.</summary>
public static class LegacyImport
{
    public const string FileName = "UserData.txt";

    private record FileShape(List<ActivityShape>? TimedActivities);
    private record ActivityShape(string? ProjectName, string? Name, DateTime Start, DateTime End);

    public static List<LegacyActivity> Read(string path)
    {
        try
        {
            var file = JsonSerializer.Deserialize<FileShape>(File.ReadAllText(path));
            return file?.TimedActivities is { } activities
                ? [.. activities.Select(a => new LegacyActivity(
                    string.IsNullOrWhiteSpace(a.ProjectName) ? "Unknown" : a.ProjectName.Trim(),
                    a.Name?.Trim() ?? "", ToUtc(a.Start), ToUtc(a.End)))]
                : throw new TrackerException("That file doesn't have any Timed activities in it.");
        }
        catch (JsonException ex)
        {
            throw new TrackerException($"That doesn't look like a Timed {FileName} file. {ex.Message}");
        }
    }

    /// <summary>
    /// Early records have an offset, later ones are UTC. Times changed on the old edit screen lost their UTC marker
    /// but were still shown and typed in as UTC.
    /// </summary>
    private static DateTime ToUtc(DateTime time) => time.Kind switch
    {
        DateTimeKind.Local => time.ToUniversalTime(),
        DateTimeKind.Unspecified => DateTime.SpecifyKind(time, DateTimeKind.Utc),
        _ => time,
    };
}
