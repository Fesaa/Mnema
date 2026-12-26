using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mnema.Database.Migrations;

/// <inheritdoc />
public partial class _20261226193726_PostgresAddChapterPurchases : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "Price",
            table: "MonitoredChapters",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "BackgroundUrl",
            table: "MonitoredSeries",
            type: "text",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "ChapterPurchases",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                MonitoredSeriesId = table.Column<Guid>(type: "uuid", nullable: true),
                SeriesTitle = table.Column<string>(type: "text", nullable: false),
                Provider = table.Column<int>(type: "integer", nullable: false),
                ExternalId = table.Column<string>(type: "text", nullable: false),
                ChapterId = table.Column<string>(type: "text", nullable: false),
                Title = table.Column<string>(type: "text", nullable: false),
                CoverUrl = table.Column<string>(type: "text", nullable: true),
                Language = table.Column<string>(type: "text", nullable: false),
                Order = table.Column<int>(type: "integer", nullable: false),
                Price = table.Column<int>(type: "integer", nullable: true),
                State = table.Column<int>(type: "integer", nullable: false),
                FailureReason = table.Column<string>(type: "text", nullable: true),
                CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                LastModifiedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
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
