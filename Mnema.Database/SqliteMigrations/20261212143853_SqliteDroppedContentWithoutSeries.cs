using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mnema.Database.SqliteMigrations;

/// <inheritdoc />
public partial class SqliteDroppedContentWithoutSeries : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_DroppedContent_MonitoredSeries_MonitoredSeriesId",
            table: "DroppedContent");

        migrationBuilder.AlterColumn<Guid>(
            name: "MonitoredSeriesId",
            table: "DroppedContent",
            type: "TEXT",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "TEXT");

        migrationBuilder.AddColumn<string>(
            name: "BaseDir",
            table: "DroppedContent",
            type: "TEXT",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "CoverUrl",
            table: "DroppedContent",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Metadata",
            table: "DroppedContent",
            type: "TEXT",
            nullable: false,
            defaultValue: "{}");

        migrationBuilder.AddColumn<string>(
            name: "Summary",
            table: "DroppedContent",
            type: "TEXT",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "Title",
            table: "DroppedContent",
            type: "TEXT",
            nullable: false,
            defaultValue: "");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "BaseDir",
            table: "DroppedContent");

        migrationBuilder.DropColumn(
            name: "CoverUrl",
            table: "DroppedContent");

        migrationBuilder.DropColumn(
            name: "Metadata",
            table: "DroppedContent");

        migrationBuilder.DropColumn(
            name: "Summary",
            table: "DroppedContent");

        migrationBuilder.DropColumn(
            name: "Title",
            table: "DroppedContent");

        migrationBuilder.AlterColumn<Guid>(
            name: "MonitoredSeriesId",
            table: "DroppedContent",
            type: "TEXT",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
            oldClrType: typeof(Guid),
            oldType: "TEXT",
            oldNullable: true);

        migrationBuilder.AddForeignKey(
            name: "FK_DroppedContent_MonitoredSeries_MonitoredSeriesId",
            table: "DroppedContent",
            column: "MonitoredSeriesId",
            principalTable: "MonitoredSeries",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }
}
