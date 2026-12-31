using Notrelix.Integration.Tests.Containers;
using Npgsql;

namespace Notrelix.Integration.Tests.Billing;

/// <summary>
/// Invoices, usage and the history of billing are evidence: deleting anything outside Billing (a workspace, a person, an
/// account) takes none of it along.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingEvidenceRetentionTests(AppRoleTestContainer fixture)
{
    [Fact]
    public async Task NothingOutsideBilling_CascadesIntoBilling()
    {
        await using var connection = new NpgsqlConnection(fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT coalesce(string_agg(c.conname, ', '), '')
              FROM pg_constraint c
              JOIN pg_class child ON child.oid = c.conrelid JOIN pg_namespace cn ON cn.oid = child.relnamespace
              JOIN pg_class parent ON parent.oid = c.confrelid JOIN pg_namespace pn ON pn.oid = parent.relnamespace
             WHERE c.contype = 'f' AND c.confdeltype IN ('c', 'n', 'd') AND cn.nspname = 'billing' AND pn.nspname <> 'billing'
            """, connection);

        ((string)(await command.ExecuteScalarAsync())!).Should().BeEmpty();
    }
}
