using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddScimProvisioning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid[]>(
                name: "default_workspace_ids",
                schema: "account",
                table: "scim_directories",
                type: "uuid[]",
                nullable: false,
                defaultValue: new Guid[0]);

            migrationBuilder.AddColumn<string>(
                name: "default_workspace_role",
                schema: "account",
                table: "scim_directories",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Member");

            migrationBuilder.CreateTable(
                name: "scim_users",
                schema: "account",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_name = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    external_id = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    display_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    given_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    family_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    created_by_directory = table.Column<bool>(type: "boolean", nullable: false),
                    provisioned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_scim_users", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_scim_directories_account",
                schema: "account",
                table: "scim_directories",
                column: "account_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_scim_directories_token",
                schema: "account",
                table: "scim_directories",
                column: "bearer_token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_scim_users_account_external_id",
                schema: "account",
                table: "scim_users",
                columns: new[] { "account_id", "external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_scim_users_account_user",
                schema: "account",
                table: "scim_users",
                columns: new[] { "account_id", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_scim_users_account_user_name",
                schema: "account",
                table: "scim_users",
                columns: new[] { "account_id", "user_name" },
                unique: true);

            // Every published Enterprise revision gets directory provisioning; a limit that exists is never changed.
            migrationBuilder.Sql("""
                INSERT INTO billing.plan_limits (id, plan_id, feature_code, limit_value, is_unlimited)
                SELECT gen_random_uuid(), p.id, 'SCIM', 0, true
                  FROM billing.plans p
                 WHERE p.tier = 'Enterprise'
                ON CONFLICT (plan_id, feature_code) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "scim_users",
                schema: "account");

            migrationBuilder.DropIndex(
                name: "ux_scim_directories_account",
                schema: "account",
                table: "scim_directories");

            migrationBuilder.DropIndex(
                name: "ux_scim_directories_token",
                schema: "account",
                table: "scim_directories");

            migrationBuilder.DropColumn(
                name: "default_workspace_ids",
                schema: "account",
                table: "scim_directories");

            migrationBuilder.DropColumn(
                name: "default_workspace_role",
                schema: "account",
                table: "scim_directories");
        }
    }
}
