using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timed.Core.Data.Migrations;

/// <inheritdoc />
public partial class _20261214022124_DayOffMinutes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "CreditMinutes",
            table: "DaysOff",
            newName: "Minutes");

        // Days off used to hold the hours in the pattern for that day. They're all 8 hours now.
        migrationBuilder.Sql("UPDATE DaysOff SET Minutes = 480");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "Minutes",
            table: "DaysOff",
            newName: "CreditMinutes");
    }
}
