using Microsoft.Data.Sqlite;
using Timed.Core;
using Timed.Core.Data;

namespace Timed;

/// <summary>Copies the database to the chosen folder every hour, and when the app closes. One file is kept per day.</summary>
internal class Backups(TimedStore store, Tracker tracker)
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);
    private static readonly TimeSpan ClosingLimit = TimeSpan.FromSeconds(4); // Windows gives apps 5 seconds to close.

    private DateTime last;

    public string? Error { get; private set; }

    public async Task RunIfDue()
    {
        if (tracker.Now - last > Interval)
        {
            last = tracker.Now;
            await Run();
        }
    }

    public void RunSoon() => last = DateTime.MinValue;

    /// <summary>Gives up on a slow folder rather than hold up closing.</summary>
    public void RunBeforeClosing() => Task.Run(Run).Wait(ClosingLimit);

    private async Task Run()
    {
        string folder = tracker.Settings().BackupFolder;
        if (folder == "")
        {
            Error = null;
            return;
        }
        try
        {
            await Task.Run(() => store.BackUp(folder, DateOnly.FromDateTime(DateTime.Now)));
            Error = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException or ArgumentException or NotSupportedException)
        {
            Error = ex.Message;
        }
    }
}
