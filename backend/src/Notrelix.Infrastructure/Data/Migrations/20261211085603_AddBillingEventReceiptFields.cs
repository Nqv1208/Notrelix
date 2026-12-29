#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingEventReceiptFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "idx_billing_events_provider_event_id",
                schema: "billing",
                table: "billing_events");

            migrationBuilder.AddColumn<string>(
                name: "object_id",
                schema: "billing",
                table: "billing_events",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "provider_created_at",
                schema: "billing",
                table: "billing_events",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "provider_event_type",
                schema: "billing",
                table: "billing_events",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "idx_billing_events_provider_event_id",
                schema: "billing",
                table: "billing_events",
                column: "provider_event_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "idx_billing_events_provider_event_id",
                schema: "billing",
                table: "billing_events");

            migrationBuilder.DropColumn(
                name: "object_id",
                schema: "billing",
                table: "billing_events");

            migrationBuilder.DropColumn(
                name: "provider_created_at",
                schema: "billing",
                table: "billing_events");

            migrationBuilder.DropColumn(
                name: "provider_event_type",
                schema: "billing",
                table: "billing_events");

            migrationBuilder.CreateIndex(
                name: "idx_billing_events_provider_event_id",
                schema: "billing",
                table: "billing_events",
                column: "provider_event_id");
        }
    }
}
