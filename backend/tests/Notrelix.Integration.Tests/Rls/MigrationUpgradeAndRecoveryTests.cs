using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Integration.Tests.Containers;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// Deploy upgrades an existing database, and a stuck development database is recreated. Both run on scratch
/// databases inside the shared container, so the fixture database is never touched.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class MigrationUpgradeAndRecoveryTests
{
    private readonly PostgresTestContainer _db;

    public MigrationUpgradeAndRecoveryTests(PostgresTestContainer db) => _db = db;

    [Fact]
    public async Task NewestMigration_UpgradesADatabaseThatAlreadyHasPolicies_AndPoliciesRemain()
    {
        await using var scratch = await ScratchDatabase.CreateAsync(_db);
        await using var context = scratch.CreateContext();
        var migrations = context.Database.GetMigrations().ToList();
        var previous = migrations[^2];

        await context.GetService<IMigrator>().MigrateAsync(previous);
        await Apply(context);
        (await scratch.ScalarAsync<long>("SELECT count(*) FROM ops.\"__EFMigrationsHistory\""))
            .Should().Be(migrations.Count - 1, "the database starts one migration behind, as a deployed one does");

        await context.Database.MigrateAsync();
        await Apply(context);

        (await scratch.ScalarAsync<long>("SELECT count(*) FROM ops.\"__EFMigrationsHistory\""))
            .Should().Be(migrations.Count);
        (await scratch.UnprotectedTablesAsync()).Should().BeEmpty(
            "every table, including those the newest migration added, has forced row-level security and a policy");
    }

    [Fact]
    public async Task FailedMigration_RollsBackAsAWhole_AndARecreatedDatabaseStartsClean()
    {
        string failedId;
        await using (var stuck = await ScratchDatabase.CreateAsync(_db))
        {
            await using var context = stuck.CreateContext();
            var migrations = context.Database.GetMigrations().ToList();
            var failedIndex = migrations.FindIndex(m => m.EndsWith("_AddBillingOperations", StringComparison.Ordinal));
            failedId = migrations[failedIndex];
            await context.GetService<IMigrator>().MigrateAsync(migrations[failedIndex - 1]);

            // The billing operations migration creates a table and then an index; a relation already holding the
            // index name fails it after the table statement has run. Later migrations never get to run.
            await stuck.ExecuteAsync("CREATE SEQUENCE billing.idx_billing_operations_account_requested");

            var act = () => context.Database.MigrateAsync();
            await act.Should().ThrowAsync<PostgresException>();

            (await stuck.ScalarAsync<long>(
                    "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
                    "WHERE n.nspname = 'billing' AND c.relname = 'billing_operations'"))
                .Should().Be(0, "the failed migration rolled back as a whole, including its first statement");
            (await stuck.ScalarAsync<long>(
                    $"SELECT count(*) FROM ops.\"__EFMigrationsHistory\" WHERE migration_id = '{failedId}'"))
                .Should().Be(0);
        }

        await using var fresh = await ScratchDatabase.CreateAsync(_db);
        await using var freshContext = fresh.CreateContext();
        await freshContext.Database.MigrateAsync();
        await Apply(freshContext);

        (await fresh.ScalarAsync<long>("SELECT count(*) FROM ops.\"__EFMigrationsHistory\""))
            .Should().Be(freshContext.Database.GetMigrations().Count());
        (await fresh.UnprotectedTablesAsync()).Should().BeEmpty();
    }

    private static Task Apply(Notrelix.Infrastructure.Data.ApplicationDbContext context) =>
        new RlsPolicyApplier(context, NullLogger<RlsPolicyApplier>.Instance).ApplyAsync();

    private sealed class ScratchDatabase : IAsyncDisposable
    {
        private readonly string _admin;
        private readonly string _name;

        private ScratchDatabase(string admin, string name, string connectionString)
        {
            _admin = admin;
            _name = name;
            ConnectionString = connectionString;
        }

        public string ConnectionString { get; }

        public static async Task<ScratchDatabase> CreateAsync(PostgresTestContainer db)
        {
            var name = "scratch_" + Guid.NewGuid().ToString("N");
            await using (var admin = new NpgsqlConnection(db.OwnerConnectionString))
            {
                await admin.OpenAsync();
                await using var create = new NpgsqlCommand($"CREATE DATABASE {name}", admin);
                await create.ExecuteNonQueryAsync();
            }

            var cs = new NpgsqlConnectionStringBuilder(db.OwnerConnectionString) { Database = name, Pooling = false }.ConnectionString;
            return new ScratchDatabase(db.OwnerConnectionString, name, cs);
        }

        public Notrelix.Infrastructure.Data.ApplicationDbContext CreateContext() =>
            PostgresTestContainer.CreateContextFor(ConnectionString, new Notrelix.Testing.Application.Fakes.FakeCurrentTenantContext());

        public async Task ExecuteAsync(string sql)
        {
            await using var connection = new NpgsqlConnection(ConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync();
        }

        public async Task<T> ScalarAsync<T>(string sql)
        {
            await using var connection = new NpgsqlConnection(ConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(sql, connection);
            return (T)(await command.ExecuteScalarAsync())!;
        }

        public async Task<List<string>> UnprotectedTablesAsync()
        {
            await using var connection = new NpgsqlConnection(ConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("""
                SELECT n.nspname || '.' || c.relname
                  FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                 WHERE c.relkind IN ('r', 'p')
                   AND n.nspname NOT LIKE 'pg\_%' AND n.nspname NOT IN ('information_schema', 'public')
                   AND NOT (c.relrowsecurity AND c.relforcerowsecurity
                            AND EXISTS (SELECT 1 FROM pg_policies p WHERE p.schemaname = n.nspname AND p.tablename = c.relname))
                   AND n.nspname || '.' || c.relname <> 'ops.__EFMigrationsHistory'
                """, connection);
            await using var reader = await command.ExecuteReaderAsync();
            var rows = new List<string>();
            while (await reader.ReadAsync()) rows.Add(reader.GetString(0));
            return rows;
        }

        public async ValueTask DisposeAsync()
        {
            await using var admin = new NpgsqlConnection(_admin);
            await admin.OpenAsync();
            await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS {_name} WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }
}
