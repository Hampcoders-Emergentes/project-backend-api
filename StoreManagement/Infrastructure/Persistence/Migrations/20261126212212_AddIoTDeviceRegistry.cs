using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hampcoders.Electrolink.API.StoreManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIoTDeviceRegistry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_device_bindings_EdgeDeviceId",
                schema: "store_management",
                table: "device_bindings");

            migrationBuilder.DropColumn(
                name: "AuthorizedProfileId",
                schema: "store_management",
                table: "device_bindings");

            migrationBuilder.DropColumn(
                name: "EdgeDeviceId",
                schema: "store_management",
                table: "device_bindings");

            migrationBuilder.DropColumn(
                name: "LegacyPropertyId",
                schema: "store_management",
                table: "device_bindings");

            migrationBuilder.EnsureSchema(
                name: "iot_device_management");

            migrationBuilder.CreateTable(
                name: "devices",
                schema: "iot_device_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                    OwnerUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    SerialNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    FirmwareVersion = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    KeyHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ConnectionState = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    LastSeenAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ConnectionChangedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RegisteredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    KeyIssuedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DecommissionedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_devices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_devices_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_devices_ConnectionState_LastSeenAtUtc",
                schema: "iot_device_management",
                table: "devices",
                columns: new[] { "ConnectionState", "LastSeenAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_devices_OwnerUserId_StoreId",
                schema: "iot_device_management",
                table: "devices",
                columns: new[] { "OwnerUserId", "StoreId" });

            migrationBuilder.CreateIndex(
                name: "IX_devices_SerialNumber",
                schema: "iot_device_management",
                table: "devices",
                column: "SerialNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_devices_StoreId",
                schema: "iot_device_management",
                table: "devices",
                column: "StoreId");

            migrationBuilder.AddForeignKey(
                name: "FK_device_bindings_devices_DeviceId",
                schema: "store_management",
                table: "device_bindings",
                column: "DeviceId",
                principalSchema: "iot_device_management",
                principalTable: "devices",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_device_bindings_devices_DeviceId",
                schema: "store_management",
                table: "device_bindings");

            migrationBuilder.DropTable(
                name: "devices",
                schema: "iot_device_management");

            migrationBuilder.AddColumn<string>(
                name: "AuthorizedProfileId",
                schema: "store_management",
                table: "device_bindings",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "EdgeDeviceId",
                schema: "store_management",
                table: "device_bindings",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "LegacyPropertyId",
                schema: "store_management",
                table: "device_bindings",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_device_bindings_EdgeDeviceId",
                schema: "store_management",
                table: "device_bindings",
                column: "EdgeDeviceId",
                unique: true);
        }
    }
}
