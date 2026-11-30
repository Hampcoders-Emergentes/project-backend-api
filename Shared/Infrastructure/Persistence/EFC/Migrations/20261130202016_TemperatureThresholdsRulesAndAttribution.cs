using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Migrations
{
    /// <inheritdoc />
    public partial class TemperatureThresholdsRulesAndAttribution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SubjectId",
                schema: "notifications",
                table: "webhook_deliveries",
                type: "character varying(70)",
                maxLength: 70,
                nullable: true);

            migrationBuilder.AddColumn<float>(
                name: "TemperatureCelsius",
                schema: "store_management",
                table: "measurements",
                type: "real",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ThresholdsCustomizedAtUtc",
                schema: "store_management",
                table: "equipment",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<float>(
                name: "Thresholds_MaxTemperatureCelsius",
                schema: "store_management",
                table: "equipment",
                type: "real",
                nullable: false,
                defaultValue: 80f);

            migrationBuilder.AddColumn<float>(
                name: "Thresholds_WarningTemperatureCelsius",
                schema: "store_management",
                table: "equipment",
                type: "real",
                nullable: false,
                defaultValue: 60f);

            migrationBuilder.AddColumn<DateTime>(
                name: "OnDutyAssignedAtUtc",
                schema: "alert_management",
                table: "alerts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OnDutyAssignedByUserId",
                schema: "alert_management",
                table: "alerts",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OnDutyShiftId",
                schema: "alert_management",
                table: "alerts",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "UsesDefaultThresholds",
                schema: "alert_management",
                table: "alerts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Equipment whose limits already differ from the system defaults was configured by a manager before this column existed.
            migrationBuilder.Sql("""
                UPDATE store_management.equipment SET "ThresholdsCustomizedAtUtc" = now()
                WHERE "Thresholds_NominalVoltage" <> 220::real OR "Thresholds_MaxConsumptionWatts" <> 5000::real
                   OR "Thresholds_MaxCurrentAmps" <> 20::real OR "Thresholds_MinPowerFactor" <> 0.85::real
                   OR "Thresholds_NominalFrequency" <> 60::real OR "Thresholds_DisconnectionThresholdMin" <> 10
                   OR "Thresholds_NormalLimitAmps" <> 0.2::real OR "Thresholds_AlertLimitAmps" <> 0.6::real;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_webhook_deliveries_SubjectId",
                schema: "notifications",
                table: "webhook_deliveries",
                column: "SubjectId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_webhook_deliveries_SubjectId",
                schema: "notifications",
                table: "webhook_deliveries");

            migrationBuilder.DropColumn(
                name: "SubjectId",
                schema: "notifications",
                table: "webhook_deliveries");

            migrationBuilder.DropColumn(
                name: "TemperatureCelsius",
                schema: "store_management",
                table: "measurements");

            migrationBuilder.DropColumn(
                name: "ThresholdsCustomizedAtUtc",
                schema: "store_management",
                table: "equipment");

            migrationBuilder.DropColumn(
                name: "Thresholds_MaxTemperatureCelsius",
                schema: "store_management",
                table: "equipment");

            migrationBuilder.DropColumn(
                name: "Thresholds_WarningTemperatureCelsius",
                schema: "store_management",
                table: "equipment");

            migrationBuilder.DropColumn(
                name: "OnDutyAssignedAtUtc",
                schema: "alert_management",
                table: "alerts");

            migrationBuilder.DropColumn(
                name: "OnDutyAssignedByUserId",
                schema: "alert_management",
                table: "alerts");

            migrationBuilder.DropColumn(
                name: "OnDutyShiftId",
                schema: "alert_management",
                table: "alerts");

            migrationBuilder.DropColumn(
                name: "UsesDefaultThresholds",
                schema: "alert_management",
                table: "alerts");
        }
    }
}
