using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mnema.Database.SqliteMigrations;

/// <inheritdoc />
public partial class _20261229153037_SqliteIntegrationsAndPreferences : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "ForceChapterOneCover",
            table: "Preferences",
            type: "INTEGER",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<string>(
            name: "ImageFallbackStyles",
            table: "Preferences",
            type: "TEXT",
            nullable: false,
            defaultValue: "[0,1,2,3,4]");

        migrationBuilder.AddColumn<string>(
            name: "FailedMessage",
            table: "Integrations",
            type: "TEXT",
            nullable: true);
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
            name: "FailedMessage",
            table: "Integrations");
    }
}
