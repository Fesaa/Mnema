using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mnema.Database.SqliteMigrations;

/// <inheritdoc />
public partial class _20261218105954_SqliteBookFileFormatAndStagedUploads : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "BookFileFormat",
            table: "Preferences",
            type: "TEXT",
            nullable: false,
            defaultValue: "{Title}[ Vol. {Volume}][ - {BookTitle}]");

        migrationBuilder.AddColumn<bool>(
            name: "AwaitingStart",
            table: "DroppedContent",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "BookFileFormat",
            table: "Preferences");

        migrationBuilder.DropColumn(
            name: "AwaitingStart",
            table: "DroppedContent");
    }
}
