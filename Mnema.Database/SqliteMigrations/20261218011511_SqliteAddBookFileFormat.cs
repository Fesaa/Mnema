using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mnema.Database.SqliteMigrations;

/// <inheritdoc />
public partial class _20261218011511_SqliteAddBookFileFormat : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "BookFileFormat",
            table: "Preferences",
            type: "TEXT",
            nullable: false,
            // Existing installs already ran SetDefaultNamingPreferences
            defaultValue: "{Title}[ Vol. {Volume}][ - {BookTitle}]");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "BookFileFormat",
            table: "Preferences");
    }
}
