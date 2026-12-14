using Timed.Core;
using Timed.Core.Data;

namespace Timed.Tests;

public sealed class TrackerTests : IDisposable
{
    private static readonly DateOnly Monday = new(2026, 12, 14);
    private readonly TestApp app = new();
    private Tracker Tracker => app.Tracker;
    public void Dispose() => app.Dispose();

    private List<(double Start, double? End, string Tags)> Blocks() => [.. Tracker.BlocksBetween(Monday, Monday.AddDays(6)).Select(b => (
        (b.StartUtc - app.Utc(14, 0)).TotalHours,
        (b.EndUtc - app.Utc(14, 0))?.TotalHours,
        string.Join("+", b.Projects.Select(p => p.Name).Order())))];

    [Fact]
    public void Everything_survives_a_restart()
    {
        var project = Tracker.CreateProject("Portal");
        app.Worked(14, 9, 0, 2, project);
        app.Local = new DateTime(2026, 12, 14, 12, 0, 0);
        Tracker.Start(Tracker.Now, [project.Id]);
        Tracker.Heartbeat();
        app.Reopen();

        Assert.Equal([(9, 11, "Portal"), (12, null, "Portal")], Blocks());
        Assert.Equal(DateTimeKind.Utc, Tracker.Running()!.StartUtc.Kind);
        Assert.Equal(app.Utc(14, 12), Tracker.Running()!.LastSeenUtc);
        Assert.False(app.Store.IsNew);
    }

    [Fact]
    public async Task Changes_reach_the_disk_without_closing()
    {
        Tracker.CreateProject("Saved in the background");
        string copy = Directory.CreateDirectory(Path.Combine(app.Folder, "copy")).FullName;
        for (int i = 0; i < 100; i++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            try
            {
                File.Copy(app.Store.FilePath, Path.Combine(copy, TimedStore.FileName), overwrite: true);
            }
            catch (IOException)
            {
                continue; // It's being saved at this moment.
            }
            using var other = new TimedStore(copy);
            if (other.Read(db => db.Projects.Any(p => p.Name == "Saved in the background")))
            {
                return;
            }
        }
        Assert.Fail("Nothing was saved within 10 seconds.");
    }

    [Fact]
    public void Failed_save_keeps_the_data_and_recovers()
    {
        using (File.Open(app.Store.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Tracker.CreateProject("Precious");
            app.Store.Save();
            Assert.NotNull(app.Store.SaveError);
        }
        app.Store.Save();
        Assert.Null(app.Store.SaveError);
        app.Reopen();
        Assert.Contains(Tracker.Projects(), p => p.Name == "Precious");
    }

    [Fact]
    public void Starting_again_finishes_the_running_block()
    {
        app.Local = new DateTime(2026, 12, 14, 9, 0, 0);
        Tracker.Start(Tracker.Now, []);
        app.Local = app.Local.AddHours(1);
        Tracker.Start(Tracker.Now, []);
        Assert.Equal([(9, 10, ""), (10, null, "")], Blocks());
        Tracker.Stop(Tracker.Now); // Nothing recorded, so nothing kept
        Assert.Equal([(9, 10, "")], Blocks());
    }

    [Fact]
    public void Tags_can_be_added_afterwards_to_several_blocks()
    {
        var (a, b) = (Tracker.CreateProject("A"), Tracker.CreateProject("B"));
        app.Worked(14, 9, 0, 1, a);
        app.Worked(14, 10, 0, 1);
        var ids = Tracker.BlocksBetween(Monday, Monday).Select(x => x.Id).ToList();
        Tracker.Tag(ids, [b.Id], []);
        Assert.Equal(["A+B", "B"], Blocks().Select(x => x.Tags));
        Tracker.Tag(ids, [a.Id], [b.Id]);
        Assert.Equal(["A", "A"], Blocks().Select(x => x.Tags));
    }

    [Fact]
    public void Cutting_out_lunch_keeps_the_tags_either_side()
    {
        var project = Tracker.CreateProject("A");
        var lunch = Tracker.Projects().Single(p => p.Name == Defaults.Lunch);
        app.Worked(14, 9, 0, 5, project);
        Tracker.CutOut(Tracker.BlocksBetween(Monday, Monday)[0].Id, app.Utc(14, 12), app.Utc(14, 12, 30), lunch.Id);
        Assert.Equal([(9, 12, "A"), (12, 12.5, "Lunch"), (12.5, 14, "A")], Blocks());
    }

    [Fact]
    public void Cutting_idle_time_out_of_the_running_block_keeps_it_running()
    {
        app.Local = new DateTime(2026, 12, 14, 9, 0, 0);
        Tracker.Start(Tracker.Now, [Tracker.CreateProject("A").Id]);
        app.Local = app.Local.AddHours(2);
        Tracker.CutOut(Tracker.Running()!.Id, app.Utc(14, 10), Tracker.Now, null);
        Assert.Equal([(9, 10, "A"), (11, null, "A")], Blocks());
    }

    [Fact]
    public void Split_makes_two_blocks()
    {
        app.Worked(14, 9, 0, 2);
        int id = Tracker.BlocksBetween(Monday, Monday)[0].Id;
        Tracker.Split(id, app.Utc(14, 10));
        Assert.Equal([(9, 10, ""), (10, 11, "")], Blocks());
        Assert.Throws<TrackerException>(() => Tracker.Split(id, app.Utc(14, 12)));
    }

    [Fact]
    public void Overlaps_and_backwards_times_are_refused()
    {
        app.Worked(14, 9, 0, 2);
        Assert.Throws<TrackerException>(() => app.Worked(14, 10, 0, 2));
        Assert.Throws<TrackerException>(() => Tracker.Add(app.Utc(14, 13), app.Utc(14, 12), "", []));
        Assert.Throws<TrackerException>(() => Tracker.Add(app.Utc(17, 13), app.Utc(17, 14), "", [])); // Future
        app.Worked(14, 11, 0, 1); // Touching is fine
        Assert.Equal([(9, 11, ""), (11, 12, "")], Blocks());

        int id = Tracker.BlocksBetween(Monday, Monday)[0].Id;
        Assert.Throws<TrackerException>(() => Tracker.Edit(id, app.Utc(14, 9), app.Utc(14, 11, 30), "", []));
        Assert.Equal((9, 11, ""), Blocks()[0]); // A refused edit changes nothing
    }

    [Fact]
    public void Renaming_to_an_existing_name_merges()
    {
        var (a, b) = (Tracker.CreateProject("A"), Tracker.CreateProject("B"));
        app.Worked(14, 9, 0, 1, a);
        app.Worked(14, 10, 0, 1, a, b);
        Tracker.UpdateProject(a.Id, "b", true, false);
        Assert.Equal(["B", "B"], Blocks().Select(x => x.Tags));
        Assert.DoesNotContain(Tracker.Projects(), p => p.Name == "A");
    }

    [Fact]
    public void Work_items_become_projects_when_used_and_follow_title_changes()
    {
        WorkItem Item(int id, string title) => new() { Id = id, Title = title, Type = "User Story", State = "Active" };
        Tracker.SaveWorkItems([Item(1, "Old title"), Item(2, "Other")]);
        var project = Tracker.UseWorkItem(Tracker.UnusedWorkItems().Single(w => w.Id == 1));
        Assert.Equal("#1 Old title", project.DisplayName);
        Assert.Equal([2], Tracker.UnusedWorkItems().Select(w => w.Id));

        Tracker.SaveWorkItems([Item(1, "New title")]);
        Assert.Equal("New title", Tracker.Projects().Single(p => p.WorkItemId == 1).Name);
        Tracker.SaveWorkItems([]); // Closed in DevOps, but the history stays
        Assert.Contains(Tracker.Projects(), p => p.WorkItemId == 1);
    }

    [Fact]
    public void Old_data_file_imports_once_with_tasks_as_notes()
    {
        string path = Path.Combine(app.Folder, LegacyImport.FileName);
        File.WriteAllText(path, """
            {"TimedActivities":[
              {"ProjectName":"Portal","Name":"Fix login","Start":"2026-12-13T23:00:00.1234567Z","End":"2026-12-14T00:00:00Z"},
              {"ProjectName":"Break","Name":"Lunch","Start":"2026-12-14T00:00:00Z","End":"2026-12-14T00:30:00Z"},
              {"ProjectName":"Break","Name":"Cat Attack","Start":"2026-12-14T00:30:00","End":"2026-12-14T00:45:00"},
              {"ProjectName":"Portal","Name":"Backwards","Start":"2026-12-14T02:00:00Z","End":"2026-12-14T01:00:00Z"},
              {"ProjectName":"Summer","Name":"Offset","Start":"2026-12-14T02:00:00+01:00","End":"2026-12-14T03:00:00+01:00"}]}
            """);
        var activities = LegacyImport.Read(path);
        Assert.Equal(4, Tracker.Import(activities, _ => TestApp.Brisbane));
        Assert.Equal(0, Tracker.Import(activities, _ => TestApp.Brisbane));

        var blocks = Tracker.BlocksBetween(Monday, Monday);
        Assert.Equal([("Portal", "Fix login"), ("Lunch", ""), ("Break", "Cat Attack"), ("Summer", "Offset")],
            blocks.Select(b => (b.Projects.Single().Name, b.Note)));
        Assert.Equal(new DateTime(2026, 12, 14, 1, 0, 0, DateTimeKind.Utc), blocks[3].StartUtc);
        Assert.Equal([true, false, false, true], blocks.Select(b => b.CountsTowardsHours));
    }

    [Fact]
    public void Import_refuses_other_files()
    {
        string path = Path.Combine(app.Folder, "other.txt");
        File.WriteAllText(path, "hello");
        Assert.Throws<TrackerException>(() => LegacyImport.Read(path));
        File.WriteAllText(path, "{}");
        Assert.Throws<TrackerException>(() => LegacyImport.Read(path));
    }
}
