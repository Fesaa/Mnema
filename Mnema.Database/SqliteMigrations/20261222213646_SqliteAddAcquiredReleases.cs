using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mnema.Database.SqliteMigrations;

/// <inheritdoc />
public partial class _20261222213646_SqliteAddAcquiredReleases : Migration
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
            name: "AcquiredFileId",
            table: "MonitoredChapters",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "AcquiredReleaseId",
            table: "ExternalDownloads",
            type: "TEXT",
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

        migrationBuilder.CreateTable(
            name: "AcquiredReleases",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                MonitoredSeriesId = table.Column<Guid>(type: "TEXT", nullable: true),
                ReleaseProfileId = table.Column<Guid>(type: "TEXT", nullable: true),
                Provider = table.Column<int>(type: "INTEGER", nullable: false),
                ReleaseId = table.Column<string>(type: "TEXT", nullable: false),
                ExternalId = table.Column<string>(type: "TEXT", nullable: false),
                Title = table.Column<string>(type: "TEXT", nullable: false),
                DownloadUrl = table.Column<string>(type: "TEXT", nullable: true),
                ReleaseDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                Origin = table.Column<int>(type: "INTEGER", nullable: false),
                State = table.Column<int>(type: "INTEGER", nullable: false),
                FailureReason = table.Column<string>(type: "TEXT", nullable: true),
                ImportedUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                LastModifiedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AcquiredReleases", x => x.Id);
                table.ForeignKey(
                    name: "FK_AcquiredReleases_MonitoredSeries_MonitoredSeriesId",
                    column: x => x.MonitoredSeriesId,
                    principalTable: "MonitoredSeries",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_AcquiredReleases_ReleaseProfiles_ReleaseProfileId",
                    column: x => x.ReleaseProfileId,
                    principalTable: "ReleaseProfiles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "AcquiredFiles",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                AcquiredReleaseId = table.Column<Guid>(type: "TEXT", nullable: false),
                FileName = table.Column<string>(type: "TEXT", nullable: false),
                SourcePath = table.Column<string>(type: "TEXT", nullable: false),
                FileSize = table.Column<long>(type: "INTEGER", nullable: false),
                VolumeMarker = table.Column<string>(type: "TEXT", nullable: false),
                ChapterMarker = table.Column<string>(type: "TEXT", nullable: false),
                State = table.Column<int>(type: "INTEGER", nullable: false),
                ScoreAtGrab = table.Column<int>(type: "INTEGER", nullable: true),
                ImportedPath = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AcquiredFiles", x => x.Id);
                table.ForeignKey(
                    name: "FK_AcquiredFiles_AcquiredReleases_AcquiredReleaseId",
                    column: x => x.AcquiredReleaseId,
                    principalTable: "AcquiredReleases",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MonitoredSeries_ReleaseProfileId",
            table: "MonitoredSeries",
            column: "ReleaseProfileId");

        migrationBuilder.CreateIndex(
            name: "IX_MonitoredChapters_AcquiredFileId",
            table: "MonitoredChapters",
            column: "AcquiredFileId");

        migrationBuilder.CreateIndex(
            name: "IX_ExternalDownloads_AcquiredReleaseId",
            table: "ExternalDownloads",
            column: "AcquiredReleaseId");

        migrationBuilder.CreateIndex(
            name: "IX_AcquiredFiles_AcquiredReleaseId",
            table: "AcquiredFiles",
            column: "AcquiredReleaseId");

        migrationBuilder.CreateIndex(
            name: "IX_AcquiredFiles_ImportedPath",
            table: "AcquiredFiles",
            column: "ImportedPath");

        migrationBuilder.CreateIndex(
            name: "IX_AcquiredReleases_ExternalId",
            table: "AcquiredReleases",
            column: "ExternalId");

        migrationBuilder.CreateIndex(
            name: "IX_AcquiredReleases_MonitoredSeriesId",
            table: "AcquiredReleases",
            column: "MonitoredSeriesId");

        migrationBuilder.CreateIndex(
            name: "IX_AcquiredReleases_Provider_ReleaseId",
            table: "AcquiredReleases",
            columns: new[] { "Provider", "ReleaseId" });

        migrationBuilder.CreateIndex(
            name: "IX_AcquiredReleases_ReleaseProfileId",
            table: "AcquiredReleases",
            column: "ReleaseProfileId");

        migrationBuilder.AddForeignKey(
            name: "FK_ExternalDownloads_AcquiredReleases_AcquiredReleaseId",
            table: "ExternalDownloads",
            column: "AcquiredReleaseId",
            principalTable: "AcquiredReleases",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_MonitoredChapters_AcquiredFiles_AcquiredFileId",
            table: "MonitoredChapters",
            column: "AcquiredFileId",
            principalTable: "AcquiredFiles",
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
            name: "FK_ExternalDownloads_AcquiredReleases_AcquiredReleaseId",
            table: "ExternalDownloads");

        migrationBuilder.DropForeignKey(
            name: "FK_MonitoredChapters_AcquiredFiles_AcquiredFileId",
            table: "MonitoredChapters");

        migrationBuilder.DropForeignKey(
            name: "FK_MonitoredSeries_ReleaseProfiles_ReleaseProfileId",
            table: "MonitoredSeries");

        migrationBuilder.DropTable(
            name: "AcquiredFiles");

        migrationBuilder.DropTable(
            name: "AcquiredReleases");

        migrationBuilder.DropTable(
            name: "ReleaseProfiles");

        migrationBuilder.DropIndex(
            name: "IX_MonitoredSeries_ReleaseProfileId",
            table: "MonitoredSeries");

        migrationBuilder.DropIndex(
            name: "IX_MonitoredChapters_AcquiredFileId",
            table: "MonitoredChapters");

        migrationBuilder.DropIndex(
            name: "IX_ExternalDownloads_AcquiredReleaseId",
            table: "ExternalDownloads");

        migrationBuilder.DropColumn(
            name: "ReleaseProfileId",
            table: "MonitoredSeries");

        migrationBuilder.DropColumn(
            name: "AcquiredFileId",
            table: "MonitoredChapters");

        migrationBuilder.DropColumn(
            name: "AcquiredReleaseId",
            table: "ExternalDownloads");
    }
}
