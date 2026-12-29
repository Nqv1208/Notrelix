using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Data only: every published revision of a plan gets the connection limit of its tier (Free 3, Pro 25, Enterprise
    /// unlimited). A plan that does not define a capability refuses it, and the plan seed never changes a plan that exists.
    /// </summary>
    public partial class AddConnectionCountPlanLimit : Migration
    {
        public const string Backfill = """
            INSERT INTO billing.plan_limits (id, plan_id, feature_code, limit_value, is_unlimited)
            SELECT gen_random_uuid(), p.id, 'CONNECTION_COUNT',
                   CASE p.tier WHEN 'Free' THEN 3 WHEN 'Pro' THEN 25 ELSE 0 END, p.tier = 'Enterprise'
              FROM billing.plans p
             WHERE p.tier IN ('Free', 'Pro', 'Enterprise')
            ON CONFLICT (plan_id, feature_code) DO NOTHING;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(Backfill);

        /// <summary>Forward only: a limit added here cannot be told apart from one an operator wrote.</summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
