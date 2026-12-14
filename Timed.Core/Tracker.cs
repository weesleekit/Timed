using Microsoft.EntityFrameworkCore;
using Timed.Core.Data;
using Timed.Core.Hours;

namespace Timed.Core;

/// <summary>A change that isn't allowed, with a message written for the person using the app.</summary>
public class TrackerException(string message) : Exception(message);

/// <summary>Everything the app does to blocks and projects. Blocks never overlap, and at most one is running.</summary>
public class Tracker(TimedStore store, TimeProvider clock)
{
    public DateTime Now => clock.GetUtcNow().UtcDateTime;
    public TimeZoneInfo Zone => clock.LocalTimeZone;

    /// <summary>Raised after any change that should be redrawn.</summary>
    public event Action? Changed;

    // Reading

    public Block? Running() => store.Read(db => db.Blocks.Include(b => b.Projects).FirstOrDefault(b => b.EndUtc == null));

    public DateTime? LastEnd() => store.Read(db => db.Blocks.Max(b => b.EndUtc));

    /// <summary>Blocks touching these working days, whichever time zone they were recorded in.</summary>
    public List<Block> BlocksBetween(DateOnly from, DateOnly to)
    {
        // Time zones run from UTC-12 to UTC+14, so a day either side covers them all.
        DateTime start = from.AddDays(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        DateTime end = to.AddDays(3).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        DateTime now = Now;

        return store.Read(db => db.Blocks.Include(b => b.Projects)
                .Where(b => b.StartUtc < end && (b.EndUtc == null || b.EndUtc > start))
                .OrderBy(b => b.StartUtc)
                .ToList())
            .FindAll(b => WorkDay.Of(b.StartUtc, b.Zone) <= to && WorkDay.Of(b.EndUtc ?? now, b.Zone) >= from);
    }

    public WeekSummary Week(DateOnly monday, IReadOnlyCollection<Block>? blocks = null)
    {
        DateOnly sunday = monday.AddDays(6);
        blocks ??= BlocksBetween(monday, sunday);
        return store.Read(db => WeekSummary.Calculate(monday, WholeMinute(Now), Zone,
            TimeSpan.FromMinutes(db.Settings.Single().ContractMinutesPerWeek),
            db.Pattern.ToList(),
            db.DaysOff.Where(d => d.Date >= monday && d.Date <= sunday).ToList(),
            blocks));
    }

    public Settings Settings() => store.Read(db => db.Settings.Single());
    public List<PatternSession> Pattern() => store.Read(db => db.Pattern.ToList());

    /// <summary>All projects, most recently used first.</summary>
    public List<Project> Projects() => store.Read(db => db.Projects
        .Select(p => new { Project = p, LastUsed = p.Blocks.Max(b => (DateTime?)b.StartUtc) })
        .ToList()
        .OrderByDescending(p => p.LastUsed ?? DateTime.MinValue)
        .ThenBy(p => p.Project.Name, StringComparer.CurrentCultureIgnoreCase)
        .Select(p => p.Project)
        .ToList());

    /// <summary>Cached work items that haven't been tagged yet, newest first.</summary>
    public List<WorkItem> UnusedWorkItems() => store.Read(db => db.WorkItems
        .Where(w => !db.Projects.Any(p => p.WorkItemId == w.Id))
        .OrderByDescending(w => w.Id)
        .ToList());

    // Recording

    /// <summary>Starts a block, finishing any that's running at the same moment.</summary>
    public void Start(DateTime startUtc, IEnumerable<int> projectIds)
    {
        startUtc = WholeMinute(startUtc);
        Change(db =>
        {
            if (db.Blocks.FirstOrDefault(b => b.EndUtc == null) is { } running)
            {
                Finish(db, running, startUtc);
            }
            var block = new Block { StartUtc = startUtc, TimeZoneId = Zone.Id, LastSeenUtc = Now, Projects = Find(db, projectIds) };
            CheckTimes(db, block);
            db.Blocks.Add(block);
        });
    }

    public void Stop(DateTime endUtc) => Change(db =>
    {
        if (db.Blocks.FirstOrDefault(b => b.EndUtc == null) is { } running)
        {
            Finish(db, running, WholeMinute(endUtc));
        }
    });

    /// <summary>Notes that the app is still alive, without redrawing anything.</summary>
    public void Heartbeat() => store.Write(db =>
    {
        if (db.Blocks.FirstOrDefault(b => b.EndUtc == null) is { } running)
        {
            running.LastSeenUtc = Now;
        }
    });

    // Editing

    public void Add(DateTime startUtc, DateTime endUtc, string note, IEnumerable<int> projectIds) => Change(db =>
    {
        var block = new Block { StartUtc = startUtc, EndUtc = endUtc, TimeZoneId = Zone.Id, Note = note, Projects = Find(db, projectIds) };
        CheckTimes(db, block);
        db.Blocks.Add(block);
    });

    public void Edit(int id, DateTime startUtc, DateTime? endUtc, string note, IEnumerable<int> projectIds) => Change(db =>
    {
        Block block = Get(db, id);
        if (block.EndUtc == null != (endUtc == null))
        {
            throw new TrackerException("This block has started or stopped since you opened it. Close this and try again.");
        }
        block.StartUtc = startUtc;
        block.EndUtc = endUtc;
        block.Note = note;
        block.Projects = Find(db, projectIds);
        CheckTimes(db, block);
    });

    public void Tag(IReadOnlyCollection<int> blockIds, IReadOnlyCollection<int> add, IReadOnlyCollection<int> remove, string? note = null) => Change(db =>
    {
        var adding = Find(db, add);
        foreach (Block block in db.Blocks.Include(b => b.Projects).Where(b => blockIds.Contains(b.Id)))
        {
            block.Projects.RemoveAll(p => remove.Contains(p.Id));
            block.Projects.AddRange(adding.Except(block.Projects).ToList());
            block.Note = note ?? block.Note;
        }
    });

    public void Delete(IReadOnlyCollection<int> blockIds) =>
        Change(db => db.Blocks.RemoveRange(db.Blocks.Where(b => blockIds.Contains(b.Id))));

    /// <summary>
    /// Takes a stretch out of a block, leaving the parts either side with the same tags and note. The stretch is
    /// tagged with <paramref name="replaceWith"/>, or left empty if that's null.
    /// </summary>
    public void CutOut(int id, DateTime fromUtc, DateTime toUtc, int? replaceWith) => Change(db =>
    {
        Block block = Get(db, id);
        DateTime blockEnd = block.EndUtc ?? Now;
        fromUtc = fromUtc < block.StartUtc ? block.StartUtc : fromUtc;
        toUtc = toUtc > blockEnd ? blockEnd : toUtc;
        if (toUtc <= fromUtc)
        {
            throw new TrackerException("That time isn't inside this block.");
        }

        if (block.EndUtc == null || toUtc < blockEnd)
        {
            db.Blocks.Add(new Block
            {
                StartUtc = toUtc,
                EndUtc = block.EndUtc,
                TimeZoneId = block.TimeZoneId,
                Note = block.Note,
                LastSeenUtc = block.LastSeenUtc,
                Projects = [.. block.Projects],
            });
        }
        if (replaceWith is { } projectId)
        {
            db.Blocks.Add(new Block { StartUtc = fromUtc, EndUtc = toUtc, TimeZoneId = block.TimeZoneId, Projects = Find(db, [projectId]) });
        }
        Finish(db, block, fromUtc);
    });

    public void Split(int id, DateTime atUtc) => Change(db =>
    {
        Block block = Get(db, id);
        if (atUtc <= block.StartUtc || atUtc >= (block.EndUtc ?? Now))
        {
            throw new TrackerException("That time isn't inside this block.");
        }
        db.Blocks.Add(new Block
        {
            StartUtc = atUtc,
            EndUtc = block.EndUtc,
            TimeZoneId = block.TimeZoneId,
            Note = block.Note,
            LastSeenUtc = block.LastSeenUtc,
            Projects = [.. block.Projects],
        });
        block.EndUtc = atUtc;
    });

    /// <summary>Marks a day as leave, which takes 8 hours off that week's target, or clears it.</summary>
    public void SetDayOff(DateOnly day, bool off) => Change(db =>
    {
        DayOff? existing = db.DaysOff.Find(day);
        if (off && existing == null)
        {
            db.DaysOff.Add(new DayOff { Date = day });
        }
        else if (!off && existing != null)
        {
            db.DaysOff.Remove(existing);
        }
    });

    // Projects

    /// <summary>Returns the existing project if there's already one with this name.</summary>
    public Project CreateProject(string name) => Change(db => GetOrAddProject(db, name));

    /// <summary>The project for a work item, created the first time it's used.</summary>
    public Project UseWorkItem(WorkItem item) => Change(db =>
    {
        if (db.Projects.FirstOrDefault(p => p.WorkItemId == item.Id) is { } existing)
        {
            return existing;
        }
        var project = new Project { Name = item.Title, WorkItemId = item.Id, ColourSlot = NextColour(db) };
        db.Projects.Add(project);
        db.SaveChanges();
        return project;
    });

    /// <summary>Renames a project. If the name is already taken, merges the two.</summary>
    public void UpdateProject(int id, string name, bool countsTowardsHours, bool hidden) => Change(db =>
    {
        name = CleanName(name);
        Project project = db.Projects.Single(p => p.Id == id);
        Project? sameName = project.WorkItemId == null ? FindByName(db, name) : null;
        if (sameName != null && sameName.Id != id)
        {
            foreach (Block block in db.Blocks.Include(b => b.Projects).Where(b => b.Projects.Any(p => p.Id == id)))
            {
                block.Projects.Remove(project);
                if (!block.Projects.Contains(sameName))
                {
                    block.Projects.Add(sameName);
                }
            }
            db.Projects.Remove(project);
            return;
        }
        project.Name = name;
        project.CountsTowardsHours = countsTowardsHours;
        project.Hidden = hidden;
    });

    // Settings

    public void SaveSettings(Settings settings, IEnumerable<PatternSession> pattern) => Change(db =>
    {
        db.Settings.Update(settings);
        db.Pattern.RemoveRange(db.Pattern);
        db.Pattern.AddRange(pattern.Select(p => new PatternSession
        {
            Day = p.Day, Start = p.Start, End = p.End, UnpaidBreakMinutes = p.UnpaidBreakMinutes,
        }));
    });

    /// <summary>Replaces the cached work items, and picks up any titles that changed.</summary>
    public void SaveWorkItems(IReadOnlyCollection<WorkItem> items) => Change(db =>
    {
        db.WorkItems.ExecuteDelete();
        db.WorkItems.AddRange(items);
        var titles = items.ToDictionary(i => i.Id, i => i.Title);
        foreach (Project project in db.Projects.Where(p => p.WorkItemId != null))
        {
            project.Name = titles.GetValueOrDefault(project.WorkItemId!.Value, project.Name);
        }
    });

    // Importing

    /// <summary>
    /// Adds history from the old version. Its tasks become notes. Anything already imported is skipped, so it's safe
    /// to run twice. Returns how many blocks were added.
    /// </summary>
    public int Import(IEnumerable<LegacyActivity> activities, Func<DateTime, TimeZoneInfo> zoneAt) => Change(db =>
    {
        var existing = db.Blocks.Where(b => b.EndUtc != null).Select(b => new { b.StartUtc, b.EndUtc }).ToList()
            .Select(b => (b.StartUtc, b.EndUtc!.Value)).ToHashSet();
        var projects = new Dictionary<string, Project>(StringComparer.CurrentCultureIgnoreCase);
        int added = 0;

        foreach (LegacyActivity activity in activities)
        {
            if (activity.EndUtc <= activity.StartUtc || !existing.Add((activity.StartUtc, activity.EndUtc)))
            {
                continue;
            }

            // Lunch used to be a task under Break. It has its own project now.
            bool lunch = activity.Project == Defaults.Break && activity.Task == Defaults.Lunch;
            string name = lunch ? Defaults.Lunch : activity.Project;
            if (!projects.TryGetValue(name, out Project? project))
            {
                projects[name] = project = GetOrAddProject(db, name);
            }

            db.Blocks.Add(new Block
            {
                StartUtc = activity.StartUtc,
                EndUtc = activity.EndUtc,
                TimeZoneId = zoneAt(activity.StartUtc).Id,
                Note = lunch || activity.Task == name ? "" : activity.Task,
                Projects = [project],
            });
            added++;
        }
        return added;
    });

    // Helpers

    /// <summary>Recording in whole minutes means times on screen are exact, so editing one can't clash by a few seconds.</summary>
    public static DateTime WholeMinute(DateTime time) => new(time.Ticks - time.Ticks % TimeSpan.TicksPerMinute, time.Kind);

    private T Change<T>(Func<TimedDb, T> change)
    {
        T result = store.Write(change);
        Changed?.Invoke();
        return result;
    }

    private void Change(Action<TimedDb> change) => Change(db =>
    {
        change(db);
        return true;
    });

    private static Block Get(TimedDb db, int id) => db.Blocks.Include(b => b.Projects).FirstOrDefault(b => b.Id == id)
        ?? throw new TrackerException("That block has been deleted.");

    private static List<Project> Find(TimedDb db, IEnumerable<int> ids)
    {
        var wanted = ids.ToList();
        return [.. db.Projects.Where(p => wanted.Contains(p.Id))];
    }

    /// <summary>Ends a block, or removes it if that leaves nothing.</summary>
    private static void Finish(TimedDb db, Block block, DateTime endUtc)
    {
        if (endUtc <= block.StartUtc)
        {
            db.Blocks.Remove(block);
        }
        else
        {
            block.EndUtc = endUtc;
        }
        db.SaveChanges();
    }

    private void CheckTimes(TimedDb db, Block block)
    {
        DateTime now = Now;
        DateTime end = block.EndUtc ?? now;
        if (end > now.AddMinutes(1) || block.StartUtc > now)
        {
            throw new TrackerException("That's in the future.");
        }
        if (block.EndUtc != null && end <= block.StartUtc)
        {
            throw new TrackerException("The end needs to be after the start.");
        }

        // Blocks are recorded in whole minutes, but imported ones have seconds. Let those overlap by less than a minute.
        DateTime latestStart = end.AddMinutes(-1);
        DateTime earliestEnd = block.StartUtc.AddMinutes(1);
        Block? clash = db.Blocks
            .Where(b => b.Id != block.Id && b.StartUtc <= latestStart && (b.EndUtc == null || b.EndUtc >= earliestEnd))
            .OrderBy(b => b.StartUtc)
            .FirstOrDefault();
        if (clash != null)
        {
            DateTime from = TimeZoneInfo.ConvertTimeFromUtc(clash.StartUtc, clash.Zone);
            string to = clash.EndUtc is { } e ? $"{TimeZoneInfo.ConvertTimeFromUtc(e, clash.Zone):HH:mm}" : "now";
            throw new TrackerException($"That overlaps the block from {from:ddd HH:mm} to {to}. Change or delete that one first.");
        }
    }

    private static Project GetOrAddProject(TimedDb db, string name)
    {
        name = CleanName(name);
        if (FindByName(db, name) is { } existing)
        {
            existing.Hidden = false;
            return existing;
        }
        var project = new Project { Name = name, ColourSlot = NextColour(db) };
        db.Projects.Add(project);
        db.SaveChanges();
        return project;
    }

    private static Project? FindByName(TimedDb db, string name) => db.Projects.Where(p => p.WorkItemId == null).AsEnumerable()
        .FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase));

    private static string CleanName(string name)
    {
        name = name.Trim();
        return name.Length > 0 ? name : throw new TrackerException("Projects need a name.");
    }

    /// <summary>
    /// The colour used by the fewest projects. Colours repeat after eight, so the timeline always shows names too.
    /// </summary>
    private static int NextColour(TimedDb db)
    {
        var used = db.Projects.Where(p => p.CountsTowardsHours && !p.Hidden).GroupBy(p => p.ColourSlot)
            .ToDictionary(g => g.Key, g => g.Count());
        return Enumerable.Range(0, 8).MinBy(slot => used.GetValueOrDefault(slot));
    }
}
