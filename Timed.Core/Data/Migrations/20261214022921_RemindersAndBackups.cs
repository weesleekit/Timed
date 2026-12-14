using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timed.Core.Data.Migrations;

/// <inheritdoc />
public partial class _20261214022921_RemindersAndBackups : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "BackupFolder",
            table: "Settings",
            type: "TEXT",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<bool>(
            name: "OpenWithWindows",
            table: "Settings",
            type: "INTEGER",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<bool>(
            name: "RemindToStart",
            table: "Settings",
            type: "INTEGER",
            nullable: false,
            defaultValue: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "BackupFolder",
            table: "Settings");

        migrationBuilder.DropColumn(
            name: "OpenWithWindows",
            table: "Settings");

        migrationBuilder.DropColumn(
            name: "RemindToStart",
            table: "Settings");
    }
}
