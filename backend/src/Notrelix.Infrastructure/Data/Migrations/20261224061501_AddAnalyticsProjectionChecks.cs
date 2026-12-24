using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAnalyticsProjectionChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "projection_checks",
                schema: "analytics",
                columns: table => new
                {
                    projection_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    checked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    verified_through = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    workspaces = table.Column<int>(type: "integer", nullable: false),
                    drifted = table.Column<int>(type: "integer", nullable: false),
                    missing_rows = table.Column<int>(type: "integer", nullable: false),
                    extra_rows = table.Column<int>(type: "integer", nullable: false),
                    stale_rows = table.Column<int>(type: "integer", nullable: false),
                    failed = table.Column<int>(type: "integer", nullable: false),
                    repaired = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_projection_checks", x => x.projection_name);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "projection_checks",
                schema: "analytics");
        }
    }
}
