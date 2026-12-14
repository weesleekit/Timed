using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Timed.Core.Data;

public class TimedDb(DbContextOptions<TimedDb> options) : DbContext(options)
{
    public DbSet<Block> Blocks => Set<Block>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<WorkItem> WorkItems => Set<WorkItem>();
    public DbSet<PatternSession> Pattern => Set<PatternSession>();
    public DbSet<DayOff> DaysOff => Set<DayOff>();
    public DbSet<Settings> Settings => Set<Settings>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcConverter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Block>().HasIndex(b => b.StartUtc);
        modelBuilder.Entity<Project>().HasIndex(p => p.WorkItemId).IsUnique();
        modelBuilder.Entity<WorkItem>().Property(w => w.Id).ValueGeneratedNever();
        modelBuilder.Entity<DayOff>().HasKey(d => d.Date);
    }

    /// <summary>SQLite doesn't keep DateTime.Kind, so refuse anything but UTC going in and restore it coming out.</summary>
    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        v => RequireUtc(v),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
    {
        private static DateTime RequireUtc(DateTime value) => value.Kind == DateTimeKind.Utc
            ? value
            : throw new InvalidOperationException($"Times are stored in UTC, but this one is {value.Kind}: {value:O}");
    }
}

/// <summary>Only used by the 'dotnet ef' command to generate migrations.</summary>
internal class DesignTimeFactory : IDesignTimeDbContextFactory<TimedDb>
{
    public TimedDb CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<TimedDb>().UseSqlite("Data Source=:memory:").Options);
}
