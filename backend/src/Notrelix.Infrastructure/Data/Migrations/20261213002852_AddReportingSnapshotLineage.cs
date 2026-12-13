using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddReportingSnapshotLineage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "metric_id",
                schema: "reporting",
                table: "reporting_snapshots",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "metric_version",
                schema: "reporting",
                table: "reporting_snapshots",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "source_cutoff",
                schema: "reporting",
                table: "reporting_snapshots",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "subject_id",
                schema: "reporting",
                table: "reporting_snapshots",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_reporting_snapshots_lineage",
                schema: "reporting",
                table: "reporting_snapshots",
                columns: new[] { "workspace_id", "subject_id", "metric_id", "metric_version", "source_cutoff" },
                unique: true,
                filter: "metric_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_reporting_snapshots_lineage",
                schema: "reporting",
                table: "reporting_snapshots");

            migrationBuilder.DropColumn(
                name: "metric_id",
                schema: "reporting",
                table: "reporting_snapshots");

            migrationBuilder.DropColumn(
                name: "metric_version",
                schema: "reporting",
                table: "reporting_snapshots");

            migrationBuilder.DropColumn(
                name: "source_cutoff",
                schema: "reporting",
                table: "reporting_snapshots");

            migrationBuilder.DropColumn(
                name: "subject_id",
                schema: "reporting",
                table: "reporting_snapshots");
        }
    }
}
