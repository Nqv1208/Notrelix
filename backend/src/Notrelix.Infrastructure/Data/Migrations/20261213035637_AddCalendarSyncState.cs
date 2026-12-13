using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCalendarSyncState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "external_calendar_id",
                schema: "integration",
                table: "calendar_integrations",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "last_sync_error_code",
                schema: "integration",
                table: "calendar_integrations",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "last_sync_event_count",
                schema: "integration",
                table: "calendar_integrations",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_synced_at",
                schema: "integration",
                table: "calendar_integrations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "sync_retry_after",
                schema: "integration",
                table: "calendar_integrations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "sync_run_id",
                schema: "integration",
                table: "calendar_integrations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "sync_started_at",
                schema: "integration",
                table: "calendar_integrations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sync_status",
                schema: "integration",
                table: "calendar_integrations",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "Idle");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "conflict_detected_at",
                schema: "integration",
                table: "calendar_event_links",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "conflict_provider_due_date",
                schema: "integration",
                table: "calendar_event_links",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "conflict_provider_title",
                schema: "integration",
                table: "calendar_event_links",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "provider_deleted_at",
                schema: "integration",
                table: "calendar_event_links",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_calendar_event_links_external",
                schema: "integration",
                table: "calendar_event_links",
                columns: new[] { "integration_id", "external_event_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_calendar_event_links_internal",
                schema: "integration",
                table: "calendar_event_links",
                columns: new[] { "integration_id", "internal_event_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_calendar_event_links_external",
                schema: "integration",
                table: "calendar_event_links");

            migrationBuilder.DropIndex(
                name: "ux_calendar_event_links_internal",
                schema: "integration",
                table: "calendar_event_links");

            migrationBuilder.DropColumn(
                name: "external_calendar_id",
                schema: "integration",
                table: "calendar_integrations");

            migrationBuilder.DropColumn(
                name: "last_sync_error_code",
                schema: "integration",
                table: "calendar_integrations");

            migrationBuilder.DropColumn(
                name: "last_sync_event_count",
                schema: "integration",
                table: "calendar_integrations");

            migrationBuilder.DropColumn(
                name: "last_synced_at",
                schema: "integration",
                table: "calendar_integrations");

            migrationBuilder.DropColumn(
                name: "sync_retry_after",
                schema: "integration",
                table: "calendar_integrations");

            migrationBuilder.DropColumn(
                name: "sync_run_id",
                schema: "integration",
                table: "calendar_integrations");

            migrationBuilder.DropColumn(
                name: "sync_started_at",
                schema: "integration",
                table: "calendar_integrations");

            migrationBuilder.DropColumn(
                name: "sync_status",
                schema: "integration",
                table: "calendar_integrations");

            migrationBuilder.DropColumn(
                name: "conflict_detected_at",
                schema: "integration",
                table: "calendar_event_links");

            migrationBuilder.DropColumn(
                name: "conflict_provider_due_date",
                schema: "integration",
                table: "calendar_event_links");

            migrationBuilder.DropColumn(
                name: "conflict_provider_title",
                schema: "integration",
                table: "calendar_event_links");

            migrationBuilder.DropColumn(
                name: "provider_deleted_at",
                schema: "integration",
                table: "calendar_event_links");
        }
    }
}
