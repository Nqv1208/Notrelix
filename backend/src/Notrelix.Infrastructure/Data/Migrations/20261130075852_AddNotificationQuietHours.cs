#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddNotificationQuietHours : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "quiet_hours_days",
                schema: "notifications",
                table: "notification_preference_sets",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "weekdays");

            migrationBuilder.AddColumn<bool>(
                name: "quiet_hours_enabled",
                schema: "notifications",
                table: "notification_preference_sets",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "quiet_hours_from",
                schema: "notifications",
                table: "notification_preference_sets",
                type: "time",
                nullable: false,
                defaultValueSql: "'21:00'");

            migrationBuilder.AddColumn<TimeOnly>(
                name: "quiet_hours_to",
                schema: "notifications",
                table: "notification_preference_sets",
                type: "time",
                nullable: false,
                defaultValueSql: "'07:00'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "quiet_hours_days",
                schema: "notifications",
                table: "notification_preference_sets");

            migrationBuilder.DropColumn(
                name: "quiet_hours_enabled",
                schema: "notifications",
                table: "notification_preference_sets");

            migrationBuilder.DropColumn(
                name: "quiet_hours_from",
                schema: "notifications",
                table: "notification_preference_sets");

            migrationBuilder.DropColumn(
                name: "quiet_hours_to",
                schema: "notifications",
                table: "notification_preference_sets");
        }
    }
}
