using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mnema.Database.SqliteMigrations;

/// <inheritdoc />
public partial class SqliteImportRunsFailureReasonAndPublicationStatus : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_ImportErrors_ImportScans_ImportScanId",
            table: "ImportErrors");

        migrationBuilder.DropForeignKey(
            name: "FK_ImportScanResults_ImportScans_ImportScanId",
            table: "ImportScanResults");

        migrationBuilder.DropForeignKey(
            name: "FK_ImportScanResults_MonitoredSeries_MonitoredSeriesId",
            table: "ImportScanResults");

        migrationBuilder.DropForeignKey(
            name: "FK_ImportScans_Integrations_IntegrationId",
            table: "ImportScans");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ImportScans",
            table: "ImportScans");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ImportScanResults",
            table: "ImportScanResults");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ImportErrors",
            table: "ImportErrors");

        migrationBuilder.RenameTable(
            name: "ImportScans",
            newName: "ImportRuns");

        migrationBuilder.RenameTable(
            name: "ImportScanResults",
            newName: "ImportCandidates");

        migrationBuilder.RenameTable(
            name: "ImportErrors",
            newName: "ImportRunErrors");

        migrationBuilder.RenameIndex(
            name: "IX_ImportScans_IntegrationId",
            table: "ImportRuns",
            newName: "IX_ImportRuns_IntegrationId");

        migrationBuilder.RenameColumn(
            name: "ImportScanId",
            table: "ImportCandidates",
            newName: "ImportRunId");

        migrationBuilder.RenameIndex(
            name: "IX_ImportScanResults_MonitoredSeriesId",
            table: "ImportCandidates",
            newName: "IX_ImportCandidates_MonitoredSeriesId");

        migrationBuilder.RenameIndex(
            name: "IX_ImportScanResults_ImportScanId_ExternalId",
            table: "ImportCandidates",
            newName: "IX_ImportCandidates_ImportRunId_ExternalId");

        migrationBuilder.RenameColumn(
            name: "ImportScanId",
            table: "ImportRunErrors",
            newName: "ImportRunId");

        migrationBuilder.RenameIndex(
            name: "IX_ImportErrors_ImportScanId",
            table: "ImportRunErrors",
            newName: "IX_ImportRunErrors_ImportRunId");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ImportRuns",
            table: "ImportRuns",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ImportCandidates",
            table: "ImportCandidates",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ImportRunErrors",
            table: "ImportRunErrors",
            column: "Id");

        migrationBuilder.AddForeignKey(
            name: "FK_ImportCandidates_ImportRuns_ImportRunId",
            table: "ImportCandidates",
            column: "ImportRunId",
            principalTable: "ImportRuns",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ImportCandidates_MonitoredSeries_MonitoredSeriesId",
            table: "ImportCandidates",
            column: "MonitoredSeriesId",
            principalTable: "MonitoredSeries",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_ImportRunErrors_ImportRuns_ImportRunId",
            table: "ImportRunErrors",
            column: "ImportRunId",
            principalTable: "ImportRuns",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ImportRuns_Integrations_IntegrationId",
            table: "ImportRuns",
            column: "IntegrationId",
            principalTable: "Integrations",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddColumn<int>(
            name: "FailureReason",
            table: "ImportCandidates",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "PublicationStatus",
            table: "MonitoredSeries",
            type: "INTEGER",
            nullable: false,
            defaultValue: 4);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "PublicationStatus",
            table: "MonitoredSeries");

        migrationBuilder.DropColumn(
            name: "FailureReason",
            table: "ImportCandidates");

        migrationBuilder.DropForeignKey(
            name: "FK_ImportCandidates_ImportRuns_ImportRunId",
            table: "ImportCandidates");

        migrationBuilder.DropForeignKey(
            name: "FK_ImportCandidates_MonitoredSeries_MonitoredSeriesId",
            table: "ImportCandidates");

        migrationBuilder.DropForeignKey(
            name: "FK_ImportRunErrors_ImportRuns_ImportRunId",
            table: "ImportRunErrors");

        migrationBuilder.DropForeignKey(
            name: "FK_ImportRuns_Integrations_IntegrationId",
            table: "ImportRuns");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ImportRuns",
            table: "ImportRuns");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ImportRunErrors",
            table: "ImportRunErrors");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ImportCandidates",
            table: "ImportCandidates");

        migrationBuilder.RenameTable(
            name: "ImportRuns",
            newName: "ImportScans");

        migrationBuilder.RenameTable(
            name: "ImportRunErrors",
            newName: "ImportErrors");

        migrationBuilder.RenameTable(
            name: "ImportCandidates",
            newName: "ImportScanResults");

        migrationBuilder.RenameIndex(
            name: "IX_ImportRuns_IntegrationId",
            table: "ImportScans",
            newName: "IX_ImportScans_IntegrationId");

        migrationBuilder.RenameColumn(
            name: "ImportRunId",
            table: "ImportErrors",
            newName: "ImportScanId");

        migrationBuilder.RenameIndex(
            name: "IX_ImportRunErrors_ImportRunId",
            table: "ImportErrors",
            newName: "IX_ImportErrors_ImportScanId");

        migrationBuilder.RenameColumn(
            name: "ImportRunId",
            table: "ImportScanResults",
            newName: "ImportScanId");

        migrationBuilder.RenameIndex(
            name: "IX_ImportCandidates_MonitoredSeriesId",
            table: "ImportScanResults",
            newName: "IX_ImportScanResults_MonitoredSeriesId");

        migrationBuilder.RenameIndex(
            name: "IX_ImportCandidates_ImportRunId_ExternalId",
            table: "ImportScanResults",
            newName: "IX_ImportScanResults_ImportScanId_ExternalId");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ImportScans",
            table: "ImportScans",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ImportErrors",
            table: "ImportErrors",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ImportScanResults",
            table: "ImportScanResults",
            column: "Id");

        migrationBuilder.AddForeignKey(
            name: "FK_ImportErrors_ImportScans_ImportScanId",
            table: "ImportErrors",
            column: "ImportScanId",
            principalTable: "ImportScans",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ImportScanResults_ImportScans_ImportScanId",
            table: "ImportScanResults",
            column: "ImportScanId",
            principalTable: "ImportScans",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ImportScanResults_MonitoredSeries_MonitoredSeriesId",
            table: "ImportScanResults",
            column: "MonitoredSeriesId",
            principalTable: "MonitoredSeries",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_ImportScans_Integrations_IntegrationId",
            table: "ImportScans",
            column: "IntegrationId",
            principalTable: "Integrations",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }
}
