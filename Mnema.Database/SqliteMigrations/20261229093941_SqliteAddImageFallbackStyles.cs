using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mnema.Database.SqliteMigrations;

/// <inheritdoc />
public partial class _20261229093941_SqliteAddImageFallbackStyles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ImageFallbackStyles",
            table: "Preferences",
            type: "TEXT",
            nullable: false,
            defaultValue: "[0,1,2,3,4]");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ImageFallbackStyles",
            table: "Preferences");
    }
}
