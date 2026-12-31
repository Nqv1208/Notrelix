using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMeteredUsage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "period_start",
                schema: "billing",
                table: "feature_usage_ledger",
                type: "timestamp with time zone",
                nullable: true);

            // One total per workspace, metric and month (the store adds to it); the period columns belong to an owned type,
            // which the model cannot index together with the owner's columns.
            migrationBuilder.CreateIndex(
                name: "ux_usage_metrics_workspace_metric_period",
                schema: "billing",
                table: "usage_metrics",
                columns: new[] { "workspace_id", "metric_key", "period_start" },
                unique: true);
            migrationBuilder.CreateIndex(
                name: "idx_usage_metrics_account_metric_period",
                schema: "billing",
                table: "usage_metrics",
                columns: new[] { "account_id", "metric_key", "period_start" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "ux_usage_metrics_workspace_metric_period", schema: "billing", table: "usage_metrics");
            migrationBuilder.DropIndex(name: "idx_usage_metrics_account_metric_period", schema: "billing", table: "usage_metrics");
            migrationBuilder.DropColumn(
                name: "period_start",
                schema: "billing",
                table: "feature_usage_ledger");
        }
    }
}
