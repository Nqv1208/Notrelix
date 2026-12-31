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

            migrationBuilder.DropIndex(name: "idx_feature_usage_ledger_workspace_id", schema: "billing", table: "feature_usage_ledger");
            migrationBuilder.CreateIndex(
                name: "idx_feature_usage_ledger_workspace_feature",
                schema: "billing",
                table: "feature_usage_ledger",
                columns: new[] { "workspace_id", "feature_code" });
            migrationBuilder.CreateIndex(
                name: "idx_feature_usage_ledger_account_feature",
                schema: "billing",
                table: "feature_usage_ledger",
                columns: new[] { "account_id", "feature_code" });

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
            migrationBuilder.DropIndex(name: "idx_feature_usage_ledger_workspace_feature", schema: "billing", table: "feature_usage_ledger");
            migrationBuilder.DropIndex(name: "idx_feature_usage_ledger_account_feature", schema: "billing", table: "feature_usage_ledger");
            migrationBuilder.CreateIndex(
                name: "idx_feature_usage_ledger_workspace_id", schema: "billing", table: "feature_usage_ledger", column: "workspace_id");
            migrationBuilder.DropColumn(
                name: "period_start",
                schema: "billing",
                table: "feature_usage_ledger");
        }
    }
}
