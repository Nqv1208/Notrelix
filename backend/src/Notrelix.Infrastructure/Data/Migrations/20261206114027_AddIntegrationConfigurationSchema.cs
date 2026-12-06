using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddIntegrationConfigurationSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "configuration_kind",
                schema: "integration",
                table: "integration_connections",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "configuration_version",
                schema: "integration",
                table: "integration_connections",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Existing connections were written before the configuration had a schema: each takes its provider's first version.
            // The table is not forced for its owner, so this sees every tenant's rows; under a role that RLS hides rows from it stops
            // instead of leaving a connection without a schema (which would not be used).
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF row_security_active('integration.integration_connections') THEN
                        RAISE EXCEPTION 'INTEGRATION_CONFIGURATION_BACKFILL_BLOCKED: row-level security applies to role %', current_user;
                    END IF;
                END $$;

                UPDATE integration.integration_connections
                   SET configuration_kind = CASE provider WHEN 'Webhook' THEN 'webhook' WHEN 'Google' THEN 'google-calendar' WHEN 'Slack' THEN 'slack' END,
                       configuration_version = 1
                 WHERE configuration_kind IS NULL AND provider IN ('Webhook', 'Google', 'Slack');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "configuration_kind",
                schema: "integration",
                table: "integration_connections");

            migrationBuilder.DropColumn(
                name: "configuration_version",
                schema: "integration",
                table: "integration_connections");
        }
    }
}
