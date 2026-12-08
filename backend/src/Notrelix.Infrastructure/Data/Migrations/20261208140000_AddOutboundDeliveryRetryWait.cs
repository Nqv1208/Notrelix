#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOutboundDeliveryRetryWait : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "next_attempt_at",
                schema: "integration",
                table: "outbound_delivery_log_entries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "retry_occurred_at",
                schema: "integration",
                table: "outbound_delivery_log_entries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "retry_payload_json",
                schema: "integration",
                table: "outbound_delivery_log_entries",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "rate_limited_until",
                schema: "integration",
                table: "integration_connections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "idx_outbound_delivery_log_entries_next_attempt",
                schema: "integration",
                table: "outbound_delivery_log_entries",
                column: "next_attempt_at",
                filter: "next_attempt_at IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "idx_outbound_delivery_log_entries_next_attempt",
                schema: "integration",
                table: "outbound_delivery_log_entries");

            migrationBuilder.DropColumn(
                name: "next_attempt_at",
                schema: "integration",
                table: "outbound_delivery_log_entries");

            migrationBuilder.DropColumn(
                name: "retry_occurred_at",
                schema: "integration",
                table: "outbound_delivery_log_entries");

            migrationBuilder.DropColumn(
                name: "retry_payload_json",
                schema: "integration",
                table: "outbound_delivery_log_entries");

            migrationBuilder.DropColumn(
                name: "rate_limited_until",
                schema: "integration",
                table: "integration_connections");
        }
    }
}
