using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddNotificationEmailDelivery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "email_handled_at",
                schema: "notifications",
                table: "notification_recipients",
                type: "timestamp with time zone",
                nullable: true);

            // Everything written before the email job existed is settled: the job never mails an old notification.
            migrationBuilder.Sql("UPDATE notifications.notification_recipients SET email_handled_at = created_at WHERE email_handled_at IS NULL;");

            // Built CONCURRENTLY (outside the migration transaction) so notification writes are not blocked while it is built.
            migrationBuilder.Sql(
                "CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_notifications_recipients_email_pending " +
                "ON notifications.notification_recipients (created_at) WHERE email_handled_at IS NULL;",
                suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS notifications.ix_notifications_recipients_email_pending;", suppressTransaction: true);

            migrationBuilder.DropColumn(
                name: "email_handled_at",
                schema: "notifications",
                table: "notification_recipients");
        }
    }
}
