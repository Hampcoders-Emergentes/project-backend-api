using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Migrations
{
    /// <inheritdoc />
    public partial class WorkerQrInvites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "worker_role_label",
                schema: "iam",
                table: "users",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "store_worker_invites",
                schema: "iam",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    store_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_by_user_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expires_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    revoked_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_store_worker_invites", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "i_x_store_worker_invites_code",
                schema: "iam",
                table: "store_worker_invites",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_store_worker_invites_store_id_revoked_at_utc",
                schema: "iam",
                table: "store_worker_invites",
                columns: new[] { "store_id", "revoked_at_utc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "store_worker_invites",
                schema: "iam");

            migrationBuilder.DropColumn(
                name: "worker_role_label",
                schema: "iam",
                table: "users");
        }
    }
}
