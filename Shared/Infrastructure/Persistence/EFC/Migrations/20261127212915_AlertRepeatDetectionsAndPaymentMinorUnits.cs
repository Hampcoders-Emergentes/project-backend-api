using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Migrations
{
    /// <inheritdoc />
    public partial class AlertRepeatDetectionsAndPaymentMinorUnits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LastDetectedAtUtc",
                schema: "alert_management",
                table: "alerts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RepeatCount",
                schema: "alert_management",
                table: "alerts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Payment amounts were stored in whole major units (Stripe cents divided by 100, cents truncated), while every
            // reader treats Money.Amount as minor units. From now on the webhook stores Stripe's minor units unchanged, so the
            // existing rows are converted to minor units too. Lost cents cannot be recovered; plan prices are whole amounts.
            migrationBuilder.Sql(@"UPDATE subscriptions.sp_payment_records SET amount = amount * 100;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"UPDATE subscriptions.sp_payment_records SET amount = amount / 100;");

            migrationBuilder.DropColumn(
                name: "LastDetectedAtUtc",
                schema: "alert_management",
                table: "alerts");

            migrationBuilder.DropColumn(
                name: "RepeatCount",
                schema: "alert_management",
                table: "alerts");
        }
    }
}
