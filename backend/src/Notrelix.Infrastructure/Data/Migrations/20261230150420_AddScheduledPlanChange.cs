#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddScheduledPlanChange : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "provider_schedule_id",
                schema: "billing",
                table: "subscriptions",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "scheduled_plan_at",
                schema: "billing",
                table: "subscriptions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "scheduled_plan_id",
                schema: "billing",
                table: "subscriptions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "scheduled_plan_set_at",
                schema: "billing",
                table: "subscriptions",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "provider_schedule_id",
                schema: "billing",
                table: "subscriptions");

            migrationBuilder.DropColumn(
                name: "scheduled_plan_at",
                schema: "billing",
                table: "subscriptions");

            migrationBuilder.DropColumn(
                name: "scheduled_plan_id",
                schema: "billing",
                table: "subscriptions");

            migrationBuilder.DropColumn(
                name: "scheduled_plan_set_at",
                schema: "billing",
                table: "subscriptions");
        }
    }
}
