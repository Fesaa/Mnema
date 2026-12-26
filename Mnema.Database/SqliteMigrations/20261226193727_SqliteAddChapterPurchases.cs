using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mnema.Database.SqliteMigrations;

/// <inheritdoc />
public partial class _20261226193727_SqliteAddChapterPurchases : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "Price",
            table: "MonitoredChapters",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "BackgroundUrl",
            table: "MonitoredSeries",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "ChapterPurchases",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                MonitoredSeriesId = table.Column<Guid>(type: "TEXT", nullable: true),
                SeriesTitle = table.Column<string>(type: "TEXT", nullable: false),
                Provider = table.Column<int>(type: "INTEGER", nullable: false),
                ExternalId = table.Column<string>(type: "TEXT", nullable: false),
                ChapterId = table.Column<string>(type: "TEXT", nullable: false),
                Title = table.Column<string>(type: "TEXT", nullable: false),
                CoverUrl = table.Column<string>(type: "TEXT", nullable: true),
                Language = table.Column<string>(type: "TEXT", nullable: false),
                Order = table.Column<int>(type: "INTEGER", nullable: false),
                Price = table.Column<int>(type: "INTEGER", nullable: true),
                State = table.Column<int>(type: "INTEGER", nullable: false),
                FailureReason = table.Column<string>(type: "TEXT", nullable: true),
                CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                LastModifiedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ChapterPurchases", x => x.Id);
                table.ForeignKey(
                    name: "FK_ChapterPurchases_MonitoredSeries_MonitoredSeriesId",
                    column: x => x.MonitoredSeriesId,
                    principalTable: "MonitoredSeries",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ChapterPurchases_MonitoredSeriesId",
            table: "ChapterPurchases",
            column: "MonitoredSeriesId");

        migrationBuilder.CreateIndex(
            name: "IX_ChapterPurchases_Provider_State",
            table: "ChapterPurchases",
            columns: new[] { "Provider", "State" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ChapterPurchases");

        migrationBuilder.DropColumn(
            name: "Price",
            table: "MonitoredChapters");

        migrationBuilder.DropColumn(
            name: "BackgroundUrl",
            table: "MonitoredSeries");
    }
}
