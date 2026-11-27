using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Migrations
{
    /// <inheritdoc />
    public partial class WorkersTechniciansPlansPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "maintenance");

            migrationBuilder.AddColumn<string>(
                name: "worker_dni",
                schema: "iam",
                table: "users",
                type: "character varying(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "worker_failed_pin_attempts",
                schema: "iam",
                table: "users",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "worker_full_name",
                schema: "iam",
                table: "users",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "worker_locked_until_utc",
                schema: "iam",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "worker_pin_hash",
                schema: "iam",
                table: "users",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "worker_provisioned_at_utc",
                schema: "iam",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "worker_provisioned_by",
                schema: "iam",
                table: "users",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "worker_store_id",
                schema: "iam",
                table: "users",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AttachedReportCount",
                schema: "alert_management",
                table: "alerts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastReportedAtUtc",
                schema: "alert_management",
                table: "alerts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ActivatedAtUtc",
                schema: "alert_management",
                table: "alert_dispatches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCritical",
                schema: "alert_management",
                table: "alert_dispatches",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "RerouteReason",
                schema: "alert_management",
                table: "alert_dispatches",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Tier",
                schema: "alert_management",
                table: "alert_dispatches",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "channel_preferences",
                schema: "profiles",
                columns: table => new
                {
                    user_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    primary_channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fallback_channel_list = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_channel_preferences", x => x.user_id);
                });

            migrationBuilder.CreateTable(
                name: "evaluation_notices",
                schema: "maintenance",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Key = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    EmittedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_evaluation_notices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_evaluation_notices_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "technicians",
                schema: "maintenance",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    FullName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Specialty = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Email = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    Company = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    CertificationNumber = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    CertificationExpiresOn = table.Column<DateOnly>(type: "date", nullable: true),
                    IsAvailable = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_technicians", x => x.Id);
                    table.ForeignKey(
                        name: "FK_technicians_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "i_x_users_worker_dni",
                schema: "iam",
                table: "users",
                column: "worker_dni",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_users_worker_store_id",
                schema: "iam",
                table: "users",
                column: "worker_store_id");

            migrationBuilder.CreateIndex(
                name: "IX_evaluation_notices_StoreId_Kind_Key",
                schema: "maintenance",
                table: "evaluation_notices",
                columns: new[] { "StoreId", "Kind", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_technicians_StoreId",
                schema: "maintenance",
                table: "technicians",
                column: "StoreId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "channel_preferences",
                schema: "profiles");

            migrationBuilder.DropTable(
                name: "evaluation_notices",
                schema: "maintenance");

            migrationBuilder.DropTable(
                name: "technicians",
                schema: "maintenance");

            migrationBuilder.DropIndex(
                name: "i_x_users_worker_dni",
                schema: "iam",
                table: "users");

            migrationBuilder.DropIndex(
                name: "i_x_users_worker_store_id",
                schema: "iam",
                table: "users");

            migrationBuilder.DropColumn(
                name: "worker_dni",
                schema: "iam",
                table: "users");

            migrationBuilder.DropColumn(
                name: "worker_failed_pin_attempts",
                schema: "iam",
                table: "users");

            migrationBuilder.DropColumn(
                name: "worker_full_name",
                schema: "iam",
                table: "users");

            migrationBuilder.DropColumn(
                name: "worker_locked_until_utc",
                schema: "iam",
                table: "users");

            migrationBuilder.DropColumn(
                name: "worker_pin_hash",
                schema: "iam",
                table: "users");

            migrationBuilder.DropColumn(
                name: "worker_provisioned_at_utc",
                schema: "iam",
                table: "users");

            migrationBuilder.DropColumn(
                name: "worker_provisioned_by",
                schema: "iam",
                table: "users");

            migrationBuilder.DropColumn(
                name: "worker_store_id",
                schema: "iam",
                table: "users");

            migrationBuilder.DropColumn(
                name: "AttachedReportCount",
                schema: "alert_management",
                table: "alerts");

            migrationBuilder.DropColumn(
                name: "LastReportedAtUtc",
                schema: "alert_management",
                table: "alerts");

            migrationBuilder.DropColumn(
                name: "ActivatedAtUtc",
                schema: "alert_management",
                table: "alert_dispatches");

            migrationBuilder.DropColumn(
                name: "IsCritical",
                schema: "alert_management",
                table: "alert_dispatches");

            migrationBuilder.DropColumn(
                name: "RerouteReason",
                schema: "alert_management",
                table: "alert_dispatches");

            migrationBuilder.DropColumn(
                name: "Tier",
                schema: "alert_management",
                table: "alert_dispatches");
        }
    }
}
