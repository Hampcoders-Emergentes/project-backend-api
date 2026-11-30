using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Migrations
{
    /// <inheritdoc />
    public partial class DomainAuditLogReportJobsAndAnomalyCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ActorName",
                schema: "audit",
                table: "audit_log_entries",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ActorRole",
                schema: "audit",
                table: "audit_log_entries",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Category",
                schema: "audit",
                table: "audit_log_entries",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ChangesJson",
                schema: "audit",
                table: "audit_log_entries",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClientChannel",
                schema: "audit",
                table: "audit_log_entries",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "EventType",
                schema: "audit",
                table: "audit_log_entries",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Summary",
                schema: "audit",
                table: "audit_log_entries",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "TargetId",
                schema: "audit",
                table: "audit_log_entries",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetName",
                schema: "audit",
                table: "audit_log_entries",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetType",
                schema: "audit",
                table: "audit_log_entries",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            // Existing rows were raw HTTP records: give them a business meaning that matches the new contract.
            migrationBuilder.Sql("""
                UPDATE audit.audit_log_entries SET "Status" = 'UNAUTHORIZED' WHERE "StatusCode" = 401;
                -- A 401 has no trustworthy store: keep anonymous noise out of the store logs.
                UPDATE audit.audit_log_entries SET "StoreId" = NULL WHERE "StatusCode" = 401;
                UPDATE audit.audit_log_entries SET
                    "EventType" = CASE
                        WHEN "StatusCode" IN (401, 403) THEN 'ACCESS_DENIED'
                        WHEN "Action" = 'AUTHENTICATE' THEN 'AUTHENTICATION'
                        WHEN "Action" = 'READ' AND "Path" ILIKE '%/download' THEN 'REPORT_EXPORTED'
                        WHEN "Action" = 'READ' THEN 'RESOURCE_READ'
                        WHEN "Action" = 'CREATE' THEN 'RESOURCE_CREATED'
                        WHEN "Action" = 'UPDATE' THEN 'RESOURCE_UPDATED'
                        ELSE 'RESOURCE_DELETED' END,
                    "Category" = CASE
                        WHEN "StatusCode" IN (401, 403) OR "Action" = 'AUTHENTICATE' THEN 'SECURITY'
                        WHEN "Resource" ILIKE '%alerts%' THEN 'ALERTS'
                        WHEN "Resource" ILIKE '%compliance%' OR "Resource" ILIKE '%certificates%' THEN 'COMPLIANCE'
                        WHEN "Action" = 'READ' AND "Path" NOT ILIKE '%/download' THEN 'HTTP_READ'
                        ELSE 'OPERATIONS' END,
                    "Summary" = left("HttpMethod" || ' ' || "Path" || ' (' || "StatusCode" || ')', 500),
                    "ClientChannel" = CASE WHEN "Resource" ILIKE '%workers/me%' OR "Resource" ILIKE '%auth/worker%' THEN 'Mobile' ELSE 'Web' END
                WHERE "EventType" = '';
                """);

            // One anomaly vocabulary: telemetry rows stored detector names, alerts used OVERVOLTAGE for voltage swells.
            migrationBuilder.Sql("""
                UPDATE store_management.measurements SET "AnomalyType" = CASE "AnomalyType"
                    WHEN 'CurrentLeakage' THEN 'CURRENT_LEAKAGE'
                    WHEN 'Overcurrent' THEN 'OVERCURRENT'
                    WHEN 'VoltageSag' THEN 'VOLTAGE_SAG'
                    WHEN 'VoltageSpike' THEN 'VOLTAGE_SWELL'
                    WHEN 'HighTemperature' THEN 'HIGH_TEMPERATURE'
                    WHEN 'MoistureHazard' THEN 'MOISTURE_HAZARD'
                    WHEN 'ConnectionLost' THEN 'CONNECTION_LOST'
                    WHEN 'UnusualConsumptionPattern' THEN 'UNUSUAL_CONSUMPTION'
                    WHEN 'ShortCircuitRisk' THEN 'SHORT_CIRCUIT_RISK'
                    WHEN 'SustainedOverconsumption' THEN 'OVERCONSUMPTION'
                    WHEN 'PowerFactorDegradation' THEN 'LOW_POWER_FACTOR'
                    WHEN 'AbnormalFrequency' THEN 'ABNORMAL_FREQUENCY'
                    ELSE "AnomalyType" END
                WHERE "AnomalyType" IS NOT NULL;
                UPDATE alert_management.alerts SET "AnomalyType" = 'VOLTAGE_SWELL' WHERE "AnomalyType" = 'OVERVOLTAGE';
                """);

            migrationBuilder.CreateTable(
                name: "report_jobs",
                schema: "analytics",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(37)", maxLength: 37, nullable: false),
                    Kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    RequestedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Format = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    FromUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ToUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    ReportId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    LastError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_report_jobs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_report_jobs_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_audit_log_entries_StoreId_Category_TimestampUtc",
                schema: "audit",
                table: "audit_log_entries",
                columns: new[] { "StoreId", "Category", "TimestampUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_report_jobs_Status_NextAttemptAtUtc",
                schema: "analytics",
                table: "report_jobs",
                columns: new[] { "Status", "NextAttemptAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_report_jobs_StoreId_CreatedAtUtc",
                schema: "analytics",
                table: "report_jobs",
                columns: new[] { "StoreId", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE alert_management.alerts SET "AnomalyType" = 'OVERVOLTAGE' WHERE "AnomalyType" = 'VOLTAGE_SWELL';
                UPDATE audit.audit_log_entries SET "Status" = 'FORBIDDEN' WHERE "Status" = 'UNAUTHORIZED';
                """);

            migrationBuilder.DropTable(
                name: "report_jobs",
                schema: "analytics");

            migrationBuilder.DropIndex(
                name: "IX_audit_log_entries_StoreId_Category_TimestampUtc",
                schema: "audit",
                table: "audit_log_entries");

            migrationBuilder.DropColumn(
                name: "ActorName",
                schema: "audit",
                table: "audit_log_entries");

            migrationBuilder.DropColumn(
                name: "ActorRole",
                schema: "audit",
                table: "audit_log_entries");

            migrationBuilder.DropColumn(
                name: "Category",
                schema: "audit",
                table: "audit_log_entries");

            migrationBuilder.DropColumn(
                name: "ChangesJson",
                schema: "audit",
                table: "audit_log_entries");

            migrationBuilder.DropColumn(
                name: "ClientChannel",
                schema: "audit",
                table: "audit_log_entries");

            migrationBuilder.DropColumn(
                name: "EventType",
                schema: "audit",
                table: "audit_log_entries");

            migrationBuilder.DropColumn(
                name: "Summary",
                schema: "audit",
                table: "audit_log_entries");

            migrationBuilder.DropColumn(
                name: "TargetId",
                schema: "audit",
                table: "audit_log_entries");

            migrationBuilder.DropColumn(
                name: "TargetName",
                schema: "audit",
                table: "audit_log_entries");

            migrationBuilder.DropColumn(
                name: "TargetType",
                schema: "audit",
                table: "audit_log_entries");
        }
    }
}
