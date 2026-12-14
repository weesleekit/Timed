using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timed.Core.Data.Migrations;

/// <inheritdoc />
public partial class _20261214010316_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Blocks",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                StartUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                EndUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                TimeZoneId = table.Column<string>(type: "TEXT", nullable: false),
                Note = table.Column<string>(type: "TEXT", nullable: false),
                LastSeenUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Blocks", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "DaysOff",
            columns: table => new
            {
                Date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                CreditMinutes = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DaysOff", x => x.Date);
            });

        migrationBuilder.CreateTable(
            name: "Pattern",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Day = table.Column<int>(type: "INTEGER", nullable: false),
                Start = table.Column<TimeOnly>(type: "TEXT", nullable: false),
                End = table.Column<TimeOnly>(type: "TEXT", nullable: false),
                UnpaidBreakMinutes = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Pattern", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Projects",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                CountsTowardsHours = table.Column<bool>(type: "INTEGER", nullable: false),
                Hidden = table.Column<bool>(type: "INTEGER", nullable: false),
                ColourSlot = table.Column<int>(type: "INTEGER", nullable: false),
                WorkItemId = table.Column<int>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Projects", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Settings",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                ContractMinutesPerWeek = table.Column<int>(type: "INTEGER", nullable: false),
                IdleMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                DevOpsOrganisation = table.Column<string>(type: "TEXT", nullable: false),
                DevOpsProject = table.Column<string>(type: "TEXT", nullable: false),
                DevOpsWorkItemTypes = table.Column<string>(type: "TEXT", nullable: false),
                DevOpsOnlyMine = table.Column<bool>(type: "INTEGER", nullable: false),
                DevOpsProtectedToken = table.Column<byte[]>(type: "BLOB", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Settings", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "WorkItems",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false),
                Title = table.Column<string>(type: "TEXT", nullable: false),
                Type = table.Column<string>(type: "TEXT", nullable: false),
                State = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WorkItems", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "BlockProject",
            columns: table => new
            {
                BlocksId = table.Column<int>(type: "INTEGER", nullable: false),
                ProjectsId = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BlockProject", x => new { x.BlocksId, x.ProjectsId });
                table.ForeignKey(
                    name: "FK_BlockProject_Blocks_BlocksId",
                    column: x => x.BlocksId,
                    principalTable: "Blocks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_BlockProject_Projects_ProjectsId",
                    column: x => x.ProjectsId,
                    principalTable: "Projects",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_BlockProject_ProjectsId",
            table: "BlockProject",
            column: "ProjectsId");

        migrationBuilder.CreateIndex(
            name: "IX_Blocks_StartUtc",
            table: "Blocks",
            column: "StartUtc");

        migrationBuilder.CreateIndex(
            name: "IX_Projects_WorkItemId",
            table: "Projects",
            column: "WorkItemId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "BlockProject");

        migrationBuilder.DropTable(
            name: "DaysOff");

        migrationBuilder.DropTable(
            name: "Pattern");

        migrationBuilder.DropTable(
            name: "Settings");

        migrationBuilder.DropTable(
            name: "WorkItems");

        migrationBuilder.DropTable(
            name: "Blocks");

        migrationBuilder.DropTable(
            name: "Projects");
    }
}
