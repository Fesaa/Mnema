using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mnema.Database.Migrations;

/// <inheritdoc />
public partial class PostgresRenameDownloadClientToIntegration : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Rename in place, so configured integrations (url, credentials) are kept
        migrationBuilder.DropPrimaryKey(
            name: "PK_DownloadClients",
            table: "DownloadClients");

        migrationBuilder.RenameTable(
            name: "DownloadClients",
            newName: "Integrations");

        migrationBuilder.RenameIndex(
            name: "IX_DownloadClients_Type",
            table: "Integrations",
            newName: "IX_Integrations_Type");

        migrationBuilder.AddPrimaryKey(
            name: "PK_Integrations",
            table: "Integrations",
            column: "Id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropPrimaryKey(
            name: "PK_Integrations",
            table: "Integrations");

        migrationBuilder.RenameTable(
            name: "Integrations",
            newName: "DownloadClients");

        migrationBuilder.RenameIndex(
            name: "IX_Integrations_Type",
            table: "DownloadClients",
            newName: "IX_DownloadClients_Type");

        migrationBuilder.AddPrimaryKey(
            name: "PK_DownloadClients",
            table: "DownloadClients",
            column: "Id");
    }
}
