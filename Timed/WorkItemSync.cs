using Timed.Core;
using Timed.Core.Data;
using Timed.Core.DevOps;

namespace Timed;

/// <summary>Fetches open work items so they can be searched without waiting, or without a connection.</summary>
internal class WorkItemSync(Tracker tracker)
{
    /// <summary>What happened last time, or null if Azure DevOps isn't set up.</summary>
    public string? Status { get; private set; }
    public bool Failed { get; private set; }

    public async Task Run()
    {
        Settings settings = tracker.Settings();
        if (settings.DevOpsOrganisation == "" || settings.DevOpsProtectedToken == null)
        {
            (Status, Failed) = (null, false);
            return;
        }

        try
        {
            string token = TokenProtector.Unprotect(settings.DevOpsProtectedToken)
                ?? throw new TrackerException("The saved access token can't be read on this PC. Enter it again in Settings.");
            var items = await Fetch(settings, token);
            tracker.SaveWorkItems(items);
            (Status, Failed) = ($"{items.Count} open work items, updated {DateTime.Now:HH:mm}", false);
        }
        catch (TrackerException ex)
        {
            (Status, Failed) = (ex.Message, true);
        }
    }

    public static async Task<List<WorkItem>> Fetch(Settings settings, string token)
    {
        using var client = new WorkItemClient(token);
        return await client.GetOpenItems(new WorkItemQuery(settings.DevOpsOrganisation, settings.DevOpsProject,
            settings.DevOpsWorkItemTypes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            settings.DevOpsOnlyMine));
    }
}
