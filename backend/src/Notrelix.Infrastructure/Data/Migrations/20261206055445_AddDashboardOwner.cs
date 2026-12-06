using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDashboardOwner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "owner_user_id",
                schema: "reporting",
                table: "dashboards",
                type: "uuid",
                nullable: true);

            // Expand-only: the column is nullable and readers fall back to created_by, so nothing breaks while this runs.
            migrationBuilder.Sql("UPDATE reporting.dashboards SET owner_user_id = created_by WHERE owner_user_id IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "owner_user_id",
                schema: "reporting",
                table: "dashboards");
        }
    }
}
