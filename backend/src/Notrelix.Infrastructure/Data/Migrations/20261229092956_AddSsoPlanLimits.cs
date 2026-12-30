using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Data only: every published Enterprise revision gets single sign-on and user provisioning. Free and Pro get no row,
    /// because a plan that does not define a yes/no capability refuses it; a limit that exists is never changed.
    /// </summary>
    public partial class AddSsoPlanLimits : Migration
    {
        public const string Backfill = """
            INSERT INTO billing.plan_limits (id, plan_id, feature_code, limit_value, is_unlimited)
            SELECT gen_random_uuid(), p.id, f.code, 0, true
              FROM billing.plans p
             CROSS JOIN (VALUES ('SSO'), ('SCIM')) AS f(code)
             WHERE p.tier = 'Enterprise'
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
