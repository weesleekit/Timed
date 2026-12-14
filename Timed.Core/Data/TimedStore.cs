using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Timed.Core.Data;

/// <summary>
/// The database runs in memory. The file is read once at start-up, and rewritten in the background shortly after
/// each change and on close. Only one copy of the app may have a folder open, or the last to save would win.
/// </summary>
public sealed class TimedStore : IDisposable
{
    public const string FileName = "Timed.db";
    private static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(1);

    private readonly Lock gate = new();
    private readonly Lock backupGate = new();
    private readonly SqliteConnection memory;
    private readonly DbContextOptions<TimedDb> options;
    private readonly Timer saveTimer;
    private bool unsaved;
    private bool disposed;

    public string FilePath { get; }

    /// <summary>The database file didn't exist before this run.</summary>
    public bool IsNew { get; }

    /// <summary>Why the last save failed, or null if it worked.</summary>
    public string? SaveError { get; private set; }

    public TimedStore(string folder)
    {
        Directory.CreateDirectory(folder);
        FilePath = Path.Combine(folder, FileName);
        IsNew = !File.Exists(FilePath);

        memory = new SqliteConnection("Data Source=:memory:");
        memory.Open();
        if (!IsNew)
        {
            using var file = OpenFile(FilePath, SqliteOpenMode.ReadOnly);
            file.BackupDatabase(memory);
        }

        options = new DbContextOptionsBuilder<TimedDb>().UseSqlite(memory).Options;
        saveTimer = new Timer(_ => Save());

        using var db = new TimedDb(options);
        db.Database.Migrate();
        if (!db.Settings.Any())
        {
            db.Settings.Add(Defaults.Settings());
            db.Pattern.AddRange(Defaults.Pattern());
            db.Projects.AddRange(Defaults.Projects());
            db.SaveChanges();
        }
        unsaved = true;
        Save();
        if (SaveError != null)
        {
            throw new IOException($"Can't write to {FilePath}: {SaveError}");
        }
    }

    public T Read<T>(Func<TimedDb, T> query)
    {
        lock (gate)
        {
            using var db = new TimedDb(options);
            db.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTrackingWithIdentityResolution;
            return query(db);
        }
    }

    public T Write<T>(Func<TimedDb, T> change)
    {
        lock (gate)
        {
            using var db = new TimedDb(options);
            T result = change(db);
            db.SaveChanges();
            unsaved = true;
            saveTimer.Change(SaveDelay, Timeout.InfiniteTimeSpan);
            return result;
        }
    }

    public void Write(Action<TimedDb> change) => Write(db =>
    {
        change(db);
        return true;
    });

    /// <summary>
    /// Writes to a temporary file and swaps it in, so the real file is always complete. The previous save is kept
    /// alongside it as Timed.db.bak.
    /// </summary>
    public void Save()
    {
        lock (gate)
        {
            if (!unsaved || disposed)
            {
                return;
            }

            try
            {
                string temporary = FilePath + ".tmp";
                CopyTo(temporary);

                if (File.Exists(FilePath))
                {
                    File.Replace(temporary, FilePath, FilePath + ".bak");
                }
                else
                {
                    File.Move(temporary, FilePath);
                }

                unsaved = false;
                SaveError = null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException)
            {
                // The data is still in memory. Keep trying, as backup and antivirus tools can hold the file for a moment.
                SaveError = ex.Message;
                saveTimer.Change(TimeSpan.FromSeconds(2), Timeout.InfiniteTimeSpan);
            }
        }
    }

    /// <summary>
    /// Puts a copy named after the date in another folder, replacing any from earlier that day, and clears out the
    /// oldest. Safe to call from any thread. The folder may be slow, so the database is only held while it's copied locally.
    /// </summary>
    public void BackUp(string folder, DateOnly date, int keep = 30)
    {
        string local = FilePath + ".backup";
        lock (backupGate)
        {
            lock (gate)
            {
                if (disposed)
                {
                    return;
                }
                CopyTo(local);
            }

            // Copied under another name first, so a sync tool never sees half a file.
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, BackupName(date));
            File.Copy(local, target + ".tmp", overwrite: true);
            File.Move(target + ".tmp", target, overwrite: true);
            File.Delete(local);

            foreach (string old in Directory.GetFiles(folder, "Timed-*.db").Where(IsBackup).OrderDescending().Skip(keep))
            {
                File.Delete(old);
            }
        }
    }

    private static string BackupName(DateOnly date) => $"Timed-{date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.db";

    /// <summary>Only ever deletes files this made.</summary>
    private static bool IsBackup(string path) =>
        DateOnly.TryParseExact(Path.GetFileNameWithoutExtension(path), "'Timed-'yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private void CopyTo(string path)
    {
        File.Delete(path);
        using var file = OpenFile(path, SqliteOpenMode.ReadWriteCreate);
        memory.BackupDatabase(file);
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed)
            {
                return;
            }
            Save();
            disposed = true;
            saveTimer.Dispose();
            memory.Dispose();
        }
    }

    private static SqliteConnection OpenFile(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = mode,
            Pooling = false,
        }.ToString());
        connection.Open();
        return connection;
    }
}
