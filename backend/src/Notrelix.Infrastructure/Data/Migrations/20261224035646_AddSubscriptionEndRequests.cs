#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSubscriptionEndRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "cancellation_changed_at",
                schema: "billing",
                table: "subscriptions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "last_applied_provider_event_rank",
                schema: "billing",
                table: "subscriptions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "subscription_id",
                schema: "billing",
                table: "billing_operations",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "idx_billing_operations_subscription",
                schema: "billing",
                table: "billing_operations",
                columns: new[] { "subscription_id", "requested_at" },
                filter: "subscription_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "idx_billing_operations_subscription",
                schema: "billing",
                table: "billing_operations");

            migrationBuilder.DropColumn(
                name: "cancellation_changed_at",
                schema: "billing",
                table: "subscriptions");

            migrationBuilder.DropColumn(
                name: "last_applied_provider_event_rank",
                schema: "billing",
                table: "subscriptions");

            migrationBuilder.DropColumn(
                name: "subscription_id",
                schema: "billing",
                table: "billing_operations");
        }
    }
}
