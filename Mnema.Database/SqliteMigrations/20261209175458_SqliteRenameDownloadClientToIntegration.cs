using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mnema.Database.SqliteMigrations;

/// <inheritdoc />
public partial class SqliteRenameDownloadClientToIntegration : Migration
{
    /// <inheritdoc />
    /// <remarks>
    ///     Renames in place, so configured integrations (url, credentials) are kept. The primary key is not
    ///     recreated as sqlite would need to rebuild the table outside a transaction, just to rename a constraint.
    ///     Its name is not used by anything, so it stays PK_DownloadClients.
    /// </remarks>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameTable(
            name: "DownloadClients",
            newName: "Integrations");

        migrationBuilder.RenameIndex(
            name: "IX_DownloadClients_Type",
            table: "Integrations",
            newName: "IX_Integrations_Type");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameTable(
            name: "Integrations",
            newName: "DownloadClients");

        migrationBuilder.RenameIndex(
            name: "IX_Integrations_Type",
            table: "DownloadClients",
            newName: "IX_DownloadClients_Type");
    }
}
