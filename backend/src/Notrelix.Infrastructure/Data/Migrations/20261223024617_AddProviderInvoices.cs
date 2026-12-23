#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddProviderInvoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "subscription_id",
                schema: "billing",
                table: "invoices",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "due_at",
                schema: "billing",
                table: "invoices",
                type: "timestamp with time zone",
                nullable: true,
                oldClrType: typeof(DateTimeOffset),
                oldType: "timestamp with time zone");

            migrationBuilder.AlterColumn<decimal>(
                name: "amount_value",
                schema: "billing",
                table: "invoices",
                type: "numeric(18,3)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,2)");

            migrationBuilder.AddColumn<decimal>(
                name: "amount_due",
                schema: "billing",
                table: "invoices",
                type: "numeric(18,3)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "buyer_name",
                schema: "billing",
                table: "invoices",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "buyer_tax_id",
                schema: "billing",
                table: "invoices",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "discount",
                schema: "billing",
                table: "invoices",
                type: "numeric(18,3)",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "issued_at",
                schema: "billing",
                table: "invoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_applied_provider_created_at",
                schema: "billing",
                table: "invoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "last_applied_provider_event_id",
                schema: "billing",
                table: "invoices",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_payment_failed_at",
                schema: "billing",
                table: "invoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "lines_truncated",
                schema: "billing",
                table: "invoices",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "paid_at",
                schema: "billing",
                table: "invoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "payment_attempts",
                schema: "billing",
                table: "invoices",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "provider_invoice_id",
                schema: "billing",
                table: "invoices",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "subtotal",
                schema: "billing",
                table: "invoices",
                type: "numeric(18,3)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "tax",
                schema: "billing",
                table: "invoices",
                type: "numeric(18,3)",
                nullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "unit_amount",
                schema: "billing",
                table: "invoice_line_items",
                type: "numeric(24,8)",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,2)");

            migrationBuilder.AlterColumn<decimal>(
                name: "quantity",
                schema: "billing",
                table: "invoice_line_items",
                type: "numeric(18,4)",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,4)");

            migrationBuilder.AlterColumn<decimal>(
                name: "amount",
                schema: "billing",
                table: "invoice_line_items",
                type: "numeric(18,3)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,2)");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "period_end",
                schema: "billing",
                table: "invoice_line_items",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "period_start",
                schema: "billing",
                table: "invoice_line_items",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "position",
                schema: "billing",
                table: "invoice_line_items",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "invoice_id",
                schema: "billing",
                table: "billing_operations",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "idx_invoices_account_issued",
                schema: "billing",
                table: "invoices",
                columns: new[] { "account_id", "issued_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_invoices_provider_invoice_id",
                schema: "billing",
                table: "invoices",
                column: "provider_invoice_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_billing_operations_invoice",
                schema: "billing",
                table: "billing_operations",
                columns: new[] { "invoice_id", "requested_at" },
                filter: "invoice_id IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_invoice_line_items_invoices_invoice_id",
                schema: "billing",
                table: "invoice_line_items",
                column: "invoice_id",
                principalSchema: "billing",
                principalTable: "invoices",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_invoice_line_items_invoices_invoice_id",
                schema: "billing",
                table: "invoice_line_items");

            migrationBuilder.DropIndex(
                name: "idx_invoices_account_issued",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropIndex(
                name: "ux_invoices_provider_invoice_id",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropIndex(
                name: "idx_billing_operations_invoice",
                schema: "billing",
                table: "billing_operations");

            migrationBuilder.DropColumn(
                name: "amount_due",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "buyer_name",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "buyer_tax_id",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "discount",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "issued_at",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "last_applied_provider_created_at",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "last_applied_provider_event_id",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "last_payment_failed_at",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "lines_truncated",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "paid_at",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "payment_attempts",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "provider_invoice_id",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "subtotal",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "tax",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "period_end",
                schema: "billing",
                table: "invoice_line_items");

            migrationBuilder.DropColumn(
                name: "period_start",
                schema: "billing",
                table: "invoice_line_items");

            migrationBuilder.DropColumn(
                name: "position",
                schema: "billing",
                table: "invoice_line_items");

            migrationBuilder.DropColumn(
                name: "invoice_id",
                schema: "billing",
                table: "billing_operations");

            migrationBuilder.AlterColumn<Guid>(
                name: "subscription_id",
                schema: "billing",
                table: "invoices",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "due_at",
                schema: "billing",
                table: "invoices",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)),
                oldClrType: typeof(DateTimeOffset),
                oldType: "timestamp with time zone",
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "amount_value",
                schema: "billing",
                table: "invoices",
                type: "numeric(18,2)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,3)");

            migrationBuilder.AlterColumn<decimal>(
                name: "unit_amount",
                schema: "billing",
                table: "invoice_line_items",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "numeric(24,8)",
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "quantity",
                schema: "billing",
                table: "invoice_line_items",
                type: "numeric(18,4)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,4)",
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "amount",
                schema: "billing",
                table: "invoice_line_items",
                type: "numeric(18,2)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,3)");
        }
    }
}
