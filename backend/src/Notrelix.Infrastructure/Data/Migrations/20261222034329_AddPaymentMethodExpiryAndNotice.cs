using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentMethodExpiryAndNotice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "declined_at",
                schema: "billing",
                table: "payment_methods",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "expiry_month",
                schema: "billing",
                table: "payment_methods",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "expiry_year",
                schema: "billing",
                table: "payment_methods",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "notice_key",
                schema: "billing",
                table: "payment_methods",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_payment_methods_account_default",
                schema: "billing",
                table: "payment_methods",
                column: "account_id",
                unique: true,
                filter: "is_default AND status = 'Active'");

            migrationBuilder.CreateIndex(
                name: "ux_payment_methods_provider_method",
                schema: "billing",
                table: "payment_methods",
                columns: new[] { "provider", "provider_method_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_payment_methods_account_default",
                schema: "billing",
                table: "payment_methods");

            migrationBuilder.DropIndex(
                name: "ux_payment_methods_provider_method",
                schema: "billing",
                table: "payment_methods");

            migrationBuilder.DropColumn(
                name: "declined_at",
                schema: "billing",
                table: "payment_methods");

            migrationBuilder.DropColumn(
                name: "expiry_month",
                schema: "billing",
                table: "payment_methods");

            migrationBuilder.DropColumn(
                name: "expiry_year",
                schema: "billing",
                table: "payment_methods");

            migrationBuilder.DropColumn(
                name: "notice_key",
                schema: "billing",
                table: "payment_methods");
        }
    }
}
