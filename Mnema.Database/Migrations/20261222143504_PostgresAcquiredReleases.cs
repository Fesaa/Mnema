using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mnema.Database.Migrations;

/// <inheritdoc />
public partial class _20261222143504_PostgresAcquiredReleases : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "AcquiredFileId",
            table: "MonitoredChapters",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "AcquiredReleaseId",
            table: "ExternalDownloads",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "AcquiredReleases",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                MonitoredSeriesId = table.Column<Guid>(type: "uuid", nullable: true),
                Provider = table.Column<int>(type: "integer", nullable: false),
                ReleaseId = table.Column<string>(type: "text", nullable: false),
                ExternalId = table.Column<string>(type: "text", nullable: false),
                Title = table.Column<string>(type: "text", nullable: false),
                DownloadUrl = table.Column<string>(type: "text", nullable: true),
                ReleaseDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                Origin = table.Column<int>(type: "integer", nullable: false),
                State = table.Column<int>(type: "integer", nullable: false),
                FailureReason = table.Column<string>(type: "text", nullable: true),
                ImportedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                LastModifiedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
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
            });

        migrationBuilder.CreateTable(
            name: "AcquiredFiles",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                AcquiredReleaseId = table.Column<Guid>(type: "uuid", nullable: false),
                FileName = table.Column<string>(type: "text", nullable: false),
                SourcePath = table.Column<string>(type: "text", nullable: false),
                FileSize = table.Column<long>(type: "bigint", nullable: false),
                VolumeMarker = table.Column<string>(type: "text", nullable: false),
                ChapterMarker = table.Column<string>(type: "text", nullable: false),
                State = table.Column<int>(type: "integer", nullable: false),
                ImportedPath = table.Column<string>(type: "text", nullable: true)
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

        migrationBuilder.DropTable(
            name: "AcquiredFiles");

        migrationBuilder.DropTable(
            name: "AcquiredReleases");

        migrationBuilder.DropIndex(
            name: "IX_MonitoredChapters_AcquiredFileId",
            table: "MonitoredChapters");

        migrationBuilder.DropIndex(
            name: "IX_ExternalDownloads_AcquiredReleaseId",
            table: "ExternalDownloads");

        migrationBuilder.DropColumn(
            name: "AcquiredFileId",
            table: "MonitoredChapters");

        migrationBuilder.DropColumn(
            name: "AcquiredReleaseId",
            table: "ExternalDownloads");
    }
}
