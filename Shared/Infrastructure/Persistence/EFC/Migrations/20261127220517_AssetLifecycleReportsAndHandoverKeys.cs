using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Migrations
{
    /// <inheritdoc />
    public partial class AssetLifecycleReportsAndHandoverKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_device_bindings_DeviceId",
                schema: "store_management",
                table: "device_bindings");

            migrationBuilder.DropIndex(
                name: "IX_device_bindings_EquipmentId",
                schema: "store_management",
                table: "device_bindings");

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAtUtc",
                schema: "store_management",
                table: "stores",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClientRequestKey",
                schema: "store_management",
                table: "shift_handover_logs",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAtUtc",
                schema: "store_management",
                table: "equipment",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UnlinkedAtUtc",
                schema: "store_management",
                table: "device_bindings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAtUtc",
                schema: "store_management",
                table: "areas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AttachedReports",
                schema: "alert_management",
                table: "alerts",
                type: "jsonb",
                nullable: true);

            // Existing alerts have no attached reports: store an empty array rather than NULL.
            migrationBuilder.Sql("UPDATE alert_management.alerts SET \"AttachedReports\" = '[]'::jsonb WHERE \"AttachedReports\" IS NULL;");

            migrationBuilder.CreateIndex(
                name: "IX_shift_handover_logs_StoreId_WorkerId_ClientRequestKey",
                schema: "store_management",
                table: "shift_handover_logs",
                columns: new[] { "StoreId", "WorkerId", "ClientRequestKey" },
                unique: true,
                filter: "\"ClientRequestKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_device_bindings_DeviceId",
                schema: "store_management",
                table: "device_bindings",
                column: "DeviceId",
                unique: true,
                filter: "\"UnlinkedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_device_bindings_EquipmentId",
                schema: "store_management",
                table: "device_bindings",
                column: "EquipmentId",
                unique: true,
                filter: "\"UnlinkedAtUtc\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_shift_handover_logs_StoreId_WorkerId_ClientRequestKey",
                schema: "store_management",
                table: "shift_handover_logs");

            migrationBuilder.DropIndex(
                name: "IX_device_bindings_DeviceId",
                schema: "store_management",
                table: "device_bindings");

            migrationBuilder.DropIndex(
                name: "IX_device_bindings_EquipmentId",
                schema: "store_management",
                table: "device_bindings");

            migrationBuilder.DropColumn(
                name: "DeletedAtUtc",
                schema: "store_management",
                table: "stores");

            migrationBuilder.DropColumn(
                name: "ClientRequestKey",
                schema: "store_management",
                table: "shift_handover_logs");

            migrationBuilder.DropColumn(
                name: "DeletedAtUtc",
                schema: "store_management",
                table: "equipment");

            migrationBuilder.DropColumn(
                name: "UnlinkedAtUtc",
                schema: "store_management",
                table: "device_bindings");

            migrationBuilder.DropColumn(
                name: "DeletedAtUtc",
                schema: "store_management",
                table: "areas");

            migrationBuilder.DropColumn(
                name: "AttachedReports",
                schema: "alert_management",
                table: "alerts");

            migrationBuilder.CreateIndex(
                name: "IX_device_bindings_DeviceId",
                schema: "store_management",
                table: "device_bindings",
                column: "DeviceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_device_bindings_EquipmentId",
                schema: "store_management",
                table: "device_bindings",
                column: "EquipmentId",
                unique: true);
        }
    }
}
