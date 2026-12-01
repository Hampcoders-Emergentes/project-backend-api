using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Migrations
{
    /// <inheritdoc />
    public partial class AnomalyReportPhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "PhotosChangedAtUtc",
                schema: "alert_management",
                table: "alerts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReportId",
                schema: "alert_management",
                table: "alerts",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "manual_reports",
                schema: "alert_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    AlertId = table.Column<string>(type: "character varying(70)", maxLength: 70, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    SubmittedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ClientRequestKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ContentFingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_manual_reports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_manual_reports_alerts_AlertId",
                        column: x => x.AlertId,
                        principalSchema: "alert_management",
                        principalTable: "alerts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_manual_reports_stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "store_management",
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "report_photo_uploads",
                schema: "alert_management",
                columns: table => new
                {
                    ProviderId = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ReportId = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    IssuedToUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    IssuedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RegisteredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_report_photo_uploads", x => x.ProviderId);
                    table.ForeignKey(
                        name: "FK_report_photo_uploads_manual_reports_ReportId",
                        column: x => x.ReportId,
                        principalSchema: "alert_management",
                        principalTable: "manual_reports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "report_photos",
                schema: "alert_management",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    AlertId = table.Column<string>(type: "character varying(70)", maxLength: 70, nullable: false),
                    ReportId = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    StoreId = table.Column<string>(type: "character varying(38)", maxLength: 38, nullable: false),
                    ProviderId = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    Format = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    Width = table.Column<int>(type: "integer", nullable: true),
                    Height = table.Column<int>(type: "integer", nullable: true),
                    UploadedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_report_photos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_report_photos_alerts_AlertId",
                        column: x => x.AlertId,
                        principalSchema: "alert_management",
                        principalTable: "alerts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_report_photos_manual_reports_ReportId",
                        column: x => x.ReportId,
                        principalSchema: "alert_management",
                        principalTable: "manual_reports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_manual_reports_AlertId",
                schema: "alert_management",
                table: "manual_reports",
                column: "AlertId");

            migrationBuilder.CreateIndex(
                name: "IX_manual_reports_StoreId_SubmittedByUserId_ClientRequestKey",
                schema: "alert_management",
                table: "manual_reports",
                columns: new[] { "StoreId", "SubmittedByUserId", "ClientRequestKey" },
                unique: true,
                filter: "\"ClientRequestKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_report_photo_uploads_RegisteredAtUtc_IssuedAtUtc",
                schema: "alert_management",
                table: "report_photo_uploads",
                columns: new[] { "RegisteredAtUtc", "IssuedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_report_photo_uploads_ReportId_IssuedAtUtc",
                schema: "alert_management",
                table: "report_photo_uploads",
                columns: new[] { "ReportId", "IssuedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_report_photos_AlertId",
                schema: "alert_management",
                table: "report_photos",
                column: "AlertId");

            migrationBuilder.CreateIndex(
                name: "IX_report_photos_ProviderId",
                schema: "alert_management",
                table: "report_photos",
                column: "ProviderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_report_photos_ReportId_UploadedAtUtc",
                schema: "alert_management",
                table: "report_photos",
                columns: new[] { "ReportId", "UploadedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "report_photo_uploads",
                schema: "alert_management");

            migrationBuilder.DropTable(
                name: "report_photos",
                schema: "alert_management");

            migrationBuilder.DropTable(
                name: "manual_reports",
                schema: "alert_management");

            migrationBuilder.DropColumn(
                name: "PhotosChangedAtUtc",
                schema: "alert_management",
                table: "alerts");

            migrationBuilder.DropColumn(
                name: "ReportId",
                schema: "alert_management",
                table: "alerts");
        }
    }
}
