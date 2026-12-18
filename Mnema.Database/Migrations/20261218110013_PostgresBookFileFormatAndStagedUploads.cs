using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mnema.Database.Migrations;

/// <inheritdoc />
public partial class _20261218110013_PostgresBookFileFormatAndStagedUploads : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "BookFileFormat",
            table: "Preferences",
            type: "text",
            nullable: false,
            defaultValue: "{Title}[ Vol. {Volume}][ - {BookTitle}]");

        migrationBuilder.AddColumn<bool>(
            name: "AwaitingStart",
            table: "DroppedContent",
            type: "boolean",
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
