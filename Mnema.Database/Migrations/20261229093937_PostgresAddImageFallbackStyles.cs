using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mnema.Database.Migrations;

/// <inheritdoc />
public partial class _20261229093937_PostgresAddImageFallbackStyles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int[]>(
            name: "ImageFallbackStyles",
            table: "Preferences",
            type: "integer[]",
            nullable: false,
            defaultValue: new[] { 0, 1, 2, 3, 4 });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ImageFallbackStyles",
            table: "Preferences");
    }
}
