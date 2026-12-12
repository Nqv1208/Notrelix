#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingTrialAndOpenSubscriptionIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string[]>(
                name: "trialed_plan_families",
                schema: "billing",
                table: "subscriptions",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'::text[]");

            // Before the index: an account that already has two open account-level rows (the race the index now prevents) keeps its
            // newest one; the older ones end as Expired, so the index can be built.
            migrationBuilder.Sql("""
                UPDATE billing.subscriptions s
                   SET status = 'Expired', version = s.version + 1
                 WHERE s.workspace_id IS NULL
                   AND s.status IN ('Trialing', 'Active', 'PastDue', 'Unpaid', 'Incomplete')
                   AND EXISTS (
                       SELECT 1 FROM billing.subscriptions n
                        WHERE n.account_id = s.account_id AND n.workspace_id IS NULL
                          AND n.status IN ('Trialing', 'Active', 'PastDue', 'Unpaid', 'Incomplete')
                          AND (n.created_at, n.id) > (s.created_at, s.id));
                """);

            migrationBuilder.CreateIndex(
                name: "ux_subscriptions_open_account",
                schema: "billing",
                table: "subscriptions",
                column: "account_id",
                unique: true,
                filter: "workspace_id IS NULL AND status IN ('Trialing', 'Active', 'PastDue', 'Unpaid', 'Incomplete')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_subscriptions_open_account",
                schema: "billing",
                table: "subscriptions");

            migrationBuilder.DropColumn(
                name: "trialed_plan_families",
                schema: "billing",
                table: "subscriptions");
        }
    }
}
