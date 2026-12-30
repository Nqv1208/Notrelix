#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingSubscriptionProviderState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_applied_provider_created_at",
                schema: "billing",
                table: "subscriptions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "last_applied_provider_event_id",
                schema: "billing",
                table: "subscriptions",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "provider_subscription_id",
                schema: "billing",
                table: "subscriptions",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "park_attempts",
                schema: "billing",
                table: "billing_events",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "idx_subscriptions_provider_subscription_id",
                schema: "billing",
                table: "subscriptions",
                column: "provider_subscription_id",
                unique: true,
                filter: "provider_subscription_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "idx_subscriptions_provider_subscription_id",
                schema: "billing",
                table: "subscriptions");

            migrationBuilder.DropColumn(
                name: "last_applied_provider_created_at",
                schema: "billing",
                table: "subscriptions");

            migrationBuilder.DropColumn(
                name: "last_applied_provider_event_id",
                schema: "billing",
                table: "subscriptions");

            migrationBuilder.DropColumn(
                name: "provider_subscription_id",
                schema: "billing",
                table: "subscriptions");

            migrationBuilder.DropColumn(
                name: "park_attempts",
                schema: "billing",
                table: "billing_events");
        }
    }
}
