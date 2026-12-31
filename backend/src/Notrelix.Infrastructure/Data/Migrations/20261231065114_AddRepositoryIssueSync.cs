using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRepositoryIssueSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "board_id",
                schema: "integration",
                table: "repository_links",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "provider_retry_at",
                schema: "integration",
                table: "repository_links",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sync_stopped_reason",
                schema: "integration",
                table: "repository_links",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "repository_issue_links",
                schema: "integration",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    repository_link_id = table.Column<Guid>(type: "uuid", nullable: false),
                    issue_number = table.Column<int>(type: "integer", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    body_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    closed = table.Column<bool>(type: "boolean", nullable: false),
                    title_frozen = table.Column<bool>(type: "boolean", nullable: false),
                    body_frozen = table.Column<bool>(type: "boolean", nullable: false),
                    item_version = table.Column<long>(type: "bigint", nullable: false),
                    issue_updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    detached = table.Column<bool>(type: "boolean", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_conflict_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_repository_issue_links", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_repository_issue_links_item",
                schema: "integration",
                table: "repository_issue_links",
                columns: new[] { "workspace_id", "item_id" });

            migrationBuilder.CreateIndex(
                name: "ux_repository_issue_links_issue",
                schema: "integration",
                table: "repository_issue_links",
                columns: new[] { "repository_link_id", "issue_number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "repository_issue_links",
                schema: "integration");

            migrationBuilder.DropColumn(
                name: "board_id",
                schema: "integration",
                table: "repository_links");

            migrationBuilder.DropColumn(
                name: "provider_retry_at",
                schema: "integration",
                table: "repository_links");

            migrationBuilder.DropColumn(
                name: "sync_stopped_reason",
                schema: "integration",
                table: "repository_links");
        }
    }
}
