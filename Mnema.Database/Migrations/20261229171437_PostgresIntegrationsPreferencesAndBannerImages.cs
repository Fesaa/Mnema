using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mnema.Database.Migrations;

/// <inheritdoc />
public partial class _20261229171437_PostgresIntegrationsPreferencesAndBannerImages : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "ForceChapterOneCover",
            table: "Preferences",
            type: "boolean",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<int[]>(
            name: "ImageFallbackStyles",
            table: "Preferences",
            type: "integer[]",
            nullable: false,
            defaultValue: new[] { 0, 1, 2, 3, 4 });

        migrationBuilder.AddColumn<string>(
            name: "BackgroundOverlayUrl",
            table: "MonitoredSeries",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "FailedMessage",
            table: "Integrations",
            type: "text",
            nullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "Key",
            table: "AuthKeys",
            type: "text",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(256)",
            oldMaxLength: 256);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ForceChapterOneCover",
            table: "Preferences");

        migrationBuilder.DropColumn(
            name: "ImageFallbackStyles",
            table: "Preferences");

        migrationBuilder.DropColumn(
            name: "BackgroundOverlayUrl",
            table: "MonitoredSeries");

        migrationBuilder.DropColumn(
            name: "FailedMessage",
            table: "Integrations");

        migrationBuilder.AlterColumn<string>(
            name: "Key",
            table: "AuthKeys",
            type: "character varying(256)",
            maxLength: 256,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "text");
    }
}
