using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mnema.Database.SqliteMigrations;

/// <inheritdoc />
public partial class SqliteIntegrationsAndImportScans : Migration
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

        migrationBuilder.RenameColumn(
            name: "Path",
            table: "ImportErrors",
            newName: "Reference");

        migrationBuilder.AddColumn<Guid>(
            name: "IntegrationId",
            table: "ImportScans",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Metadata",
            table: "ImportScans",
            type: "TEXT",
            nullable: false,
            defaultValue: "{}");

        migrationBuilder.AddColumn<int>(
            name: "Source",
            table: "ImportScans",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);

        // DirectoryImportResults becomes ImportScanResults in place, so existing scans and the decisions made on them are kept
        migrationBuilder.DropIndex(
            name: "IX_DirectoryImportResults_ImportScanId",
            table: "DirectoryImportResults");

        migrationBuilder.RenameTable(
            name: "DirectoryImportResults",
            newName: "ImportScanResults");

        migrationBuilder.RenameIndex(
            name: "IX_DirectoryImportResults_MonitoredSeriesId",
            table: "ImportScanResults",
            newName: "IX_ImportScanResults_MonitoredSeriesId");

        migrationBuilder.RenameColumn(
            name: "Directory",
            table: "ImportScanResults",
            newName: "ExternalId");

        migrationBuilder.AddColumn<int>(
            name: "MatchConfidence",
            table: "ImportScanResults",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "BaseDir",
            table: "ImportScanResults",
            type: "TEXT",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "DirectoryName",
            table: "ImportScanResults",
            type: "TEXT",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "Metadata",
            table: "ImportScanResults",
            type: "TEXT",
            nullable: false,
            defaultValue: "{}");

        // Ids on directory scans always came from the files themselves, so those were exact
        migrationBuilder.Sql("""
                             UPDATE "ImportScanResults"
                             SET "MatchConfidence" = 2
                             WHERE "ParsedMangaBakaId" > 0 OR "ParsedHardcoverId" > 0;
                             """);

        // Split the directory in where it lives (BaseDir) and its name. rtrim with the characters that aren't a
        // slash strips the last segment, leaving everything up to and including the last slash
        migrationBuilder.Sql("""
                             UPDATE "ImportScanResults"
                             SET "DirectoryName" = substr("ExternalId", length(rtrim("ExternalId", replace("ExternalId", '/', ''))) + 1),
                                 "BaseDir" = rtrim(rtrim("ExternalId", replace("ExternalId", '/', '')), '/');
                             """);

        migrationBuilder.AlterColumn<string>(
            name: "RootDir",
            table: "ImportScans",
            type: "TEXT",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "TEXT");

        migrationBuilder.CreateIndex(
            name: "IX_ImportScans_IntegrationId",
            table: "ImportScans",
            column: "IntegrationId");

        migrationBuilder.CreateIndex(
            name: "IX_ImportScanResults_ImportScanId_ExternalId",
            table: "ImportScanResults",
            columns: new[] { "ImportScanId", "ExternalId" });

        migrationBuilder.AddForeignKey(
            name: "FK_ImportScans_Integrations_IntegrationId",
            table: "ImportScans",
            column: "IntegrationId",
            principalTable: "Integrations",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The old model only knows directory scans, and no skipped results
        migrationBuilder.Sql("""DELETE FROM "ImportScans" WHERE "Source" <> 0;""");
        migrationBuilder.Sql("""UPDATE "ImportScanResults" SET "Status" = 2 WHERE "Status" = 3;""");

        migrationBuilder.DropForeignKey(
            name: "FK_ImportScans_Integrations_IntegrationId",
            table: "ImportScans");

        migrationBuilder.DropIndex(
            name: "IX_ImportScanResults_ImportScanId_ExternalId",
            table: "ImportScanResults");

        migrationBuilder.DropIndex(
            name: "IX_ImportScans_IntegrationId",
            table: "ImportScans");

        migrationBuilder.DropColumn(
            name: "MatchConfidence",
            table: "ImportScanResults");

        migrationBuilder.DropColumn(
            name: "BaseDir",
            table: "ImportScanResults");

        migrationBuilder.DropColumn(
            name: "DirectoryName",
            table: "ImportScanResults");

        migrationBuilder.DropColumn(
            name: "Metadata",
            table: "ImportScanResults");

        migrationBuilder.RenameColumn(
            name: "ExternalId",
            table: "ImportScanResults",
            newName: "Directory");

        migrationBuilder.RenameTable(
            name: "ImportScanResults",
            newName: "DirectoryImportResults");

        migrationBuilder.RenameIndex(
            name: "IX_ImportScanResults_MonitoredSeriesId",
            table: "DirectoryImportResults",
            newName: "IX_DirectoryImportResults_MonitoredSeriesId");

        migrationBuilder.CreateIndex(
            name: "IX_DirectoryImportResults_ImportScanId",
            table: "DirectoryImportResults",
            column: "ImportScanId");

        migrationBuilder.DropColumn(
            name: "IntegrationId",
            table: "ImportScans");

        migrationBuilder.DropColumn(
            name: "Metadata",
            table: "ImportScans");

        migrationBuilder.DropColumn(
            name: "Source",
            table: "ImportScans");

        migrationBuilder.RenameColumn(
            name: "Reference",
            table: "ImportErrors",
            newName: "Path");

        migrationBuilder.AlterColumn<string>(
            name: "RootDir",
            table: "ImportScans",
            type: "TEXT",
            nullable: false,
            defaultValue: "",
            oldClrType: typeof(string),
            oldType: "TEXT",
            oldNullable: true);

        migrationBuilder.RenameTable(
            name: "Integrations",
            newName: "DownloadClients");

        migrationBuilder.RenameIndex(
            name: "IX_Integrations_Type",
            table: "DownloadClients",
            newName: "IX_DownloadClients_Type");
    }
}
