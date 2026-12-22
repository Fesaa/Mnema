using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mnema.Database.SqliteMigrations;

/// <inheritdoc />
public partial class _20261222170908_SqliteReleaseProfiles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "ReleaseProfileId",
            table: "MonitoredSeries",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ReleaseProfileId",
            table: "AcquiredReleases",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "ScoreAtGrab",
            table: "AcquiredFiles",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "ReleaseProfiles",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                IsDefault = table.Column<bool>(type: "INTEGER", nullable: false),
                MinimumScore = table.Column<int>(type: "INTEGER", nullable: false),
                UpgradesEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                UpgradeUntilScore = table.Column<int>(type: "INTEGER", nullable: false),
                Rules = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "[]")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ReleaseProfiles", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MonitoredSeries_ReleaseProfileId",
            table: "MonitoredSeries",
            column: "ReleaseProfileId");

        migrationBuilder.CreateIndex(
            name: "IX_AcquiredReleases_ReleaseProfileId",
            table: "AcquiredReleases",
            column: "ReleaseProfileId");

        migrationBuilder.AddForeignKey(
            name: "FK_AcquiredReleases_ReleaseProfiles_ReleaseProfileId",
            table: "AcquiredReleases",
            column: "ReleaseProfileId",
            principalTable: "ReleaseProfiles",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_MonitoredSeries_ReleaseProfiles_ReleaseProfileId",
            table: "MonitoredSeries",
            column: "ReleaseProfileId",
            principalTable: "ReleaseProfiles",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_AcquiredReleases_ReleaseProfiles_ReleaseProfileId",
            table: "AcquiredReleases");

        migrationBuilder.DropForeignKey(
            name: "FK_MonitoredSeries_ReleaseProfiles_ReleaseProfileId",
            table: "MonitoredSeries");

        migrationBuilder.DropTable(
            name: "ReleaseProfiles");

        migrationBuilder.DropIndex(
            name: "IX_MonitoredSeries_ReleaseProfileId",
            table: "MonitoredSeries");

        migrationBuilder.DropIndex(
            name: "IX_AcquiredReleases_ReleaseProfileId",
            table: "AcquiredReleases");

        migrationBuilder.DropColumn(
            name: "ReleaseProfileId",
            table: "MonitoredSeries");

        migrationBuilder.DropColumn(
            name: "ReleaseProfileId",
            table: "AcquiredReleases");

        migrationBuilder.DropColumn(
            name: "ScoreAtGrab",
            table: "AcquiredFiles");
    }
}
