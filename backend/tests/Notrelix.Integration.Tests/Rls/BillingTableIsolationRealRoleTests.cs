using Notrelix.Application.Features.Billing.Entitlements.Services;
using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Domain.Billing.Customers;
using Notrelix.Domain.Billing.Entitlements;
using Notrelix.Domain.Billing.Operations;
using Notrelix.Domain.Billing.Payments;
using Notrelix.Domain.Billing.Plans;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Domain.Billing.Usage;
using Notrelix.Domain.SharedKernel;
using Notrelix.Infrastructure.Billing;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The billing tables on the real database roles, filled for two accounts. A request of one account (the application login)
/// reads nothing of the other's and writes no commercial state, only what it consumes; the worker login, which applies provider events, reads both.
/// Every table of the schema must be named here, so a new one is decided on before it ships.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingTableIsolationRealRoleTests : IAsyncLifetime
{
    /// <summary>The tables that hold rows of one account and are seeded below.</summary>
    private static readonly string[] AccountTables =
        ["billing_customers", "subscriptions", "invoices", "invoice_line_items", "payment_methods", "entitlements", "billing_operations", "workspace_feature_usages"];

    /// <summary>Plans and prices are the public catalogue: every account reads the same rows.</summary>
    private static readonly string[] Catalogue = ["plans", "plan_limits", "plan_prices"];

    /// <summary>
    /// Not seeded: provider receipts name no account, the others are written by nothing yet or through their own function.
    /// Their privileges are still checked.
    /// </summary>
    private static readonly string[] Others =
    [
        "billing_events", "feature_usage_ledger", "invoice_profiles", "sales_requests", "subscription_items", "usage_metric_history", "usage_metrics",
    ];

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;

    public BillingTableIsolationRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "billing-iso-a@example.com", "IsoA", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "billing-iso-b@example.com", "IsoB", "hash");
        await SeedBillingAsync(_a, "a");
        await SeedBillingAsync(_b, "b");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task SeedBillingAsync(AppRoleTenant tenant, string key)
    {
        var now = DateTimeOffset.UtcNow;
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);

        var subscription = Subscription.Create(
            tenant.AccountId, PlanCatalogSeed.ProId, SubscriptionTier.Pro, now.AddDays(-1), now.AddDays(29), tenant.User.Id, now);
        owner.BillingCustomers.Add(BillingCustomer.Create(tenant.AccountId, "cus_iso_" + key, null, now));
        owner.Subscriptions.Add(subscription);
        owner.Invoices.Add(Invoice.RecordIssued(
            tenant.AccountId, subscription.Id,
            new IssuedInvoiceFacts(
                "in_iso_" + key, "INV-" + key, Money.Create(89_000m, "VND"), 89_000m, 89_000m, null, null, now, null, null, null,
                [new IssuedInvoiceLine("Pro", 1, 89_000m, 89_000m, now, now.AddDays(30))], false),
            now));
        owner.PaymentMethods.Add(PaymentMethod.Create(
            tenant.AccountId, tenant.WorkspaceId, PaymentProvider.Stripe, "pm_iso_" + key, "4242", "visa", 12, 2030, tenant.User.Id, now));
        owner.Entitlements.Add(Entitlement.Create(
            tenant.AccountId, FeatureCode.Create(BillingCapabilityCode.MemberSeat), 50, EntitlementSource.Manual, now));
        owner.BillingOperations.Add(BillingOperation.Create(
            Guid.NewGuid(), tenant.AccountId, tenant.WorkspaceId, tenant.User.Id, BillingOperationKind.Portal, null, null, now));
        owner.WorkspaceFeatureUsages.Add(WorkspaceFeatureUsage.Create(
            tenant.AccountId, tenant.WorkspaceId, FeatureCode.Create(BillingCapabilityCode.MemberSeat), 1, 10, null, now));
        await owner.SaveChangesAsync();
    }

    /// <summary>One statement as the application login inside the request of account A, rolled back afterwards.</summary>
    private async Task<object?> AsRequestOfAAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var scope = new NpgsqlCommand(
            "SELECT set_config('app.current_user_id', @u, true), set_config('app.current_account_id', @a, true), " +
            "set_config('app.current_workspace_id', @w, true), set_config('app.request_scope', 'app', true)",
            connection, transaction))
        {
            scope.Parameters.AddWithValue("u", _a.User.Id.ToString());
            scope.Parameters.AddWithValue("a", _a.AccountId.ToString());
            scope.Parameters.AddWithValue("w", _a.WorkspaceId.ToString());
            await scope.ExecuteNonQueryAsync();
        }

        await using var command = new NpgsqlCommand(sql, connection, transaction);
        return await command.ExecuteScalarAsync();
    }

    /// <summary>
    /// UC-BIL-E01: the fact seam itself. Inside account A's request, asking about account B never returns B's grant:
    /// the rule count is not returned to somebody outside the account, so the question is refused and carries nothing.
    /// </summary>
    [Fact]
    public async Task TheCapabilityFact_AskedAboutAnotherAccount_NeverCarriesItsGrant()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using (var owner = _fixture.CreateOwnerContext(system))
        {
            owner.Entitlements.Add(Entitlement.Create(
                _b.AccountId, FeatureCode.Create(BillingCapabilityCode.AutomationRule), 777, EntitlementSource.Manual, DateTimeOffset.UtcNow));
            await owner.SaveChangesAsync();
        }

        async Task<int?> LimitOfBAsync(AppRoleTenant asking)
        {
            await using var context = _fixture.CreateAppContext(system);
            await using var transaction = await context.Database.BeginTransactionAsync();
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT set_config('app.current_user_id', {asking.User.Id.ToString()}, true), set_config('app.current_account_id', {asking.AccountId.ToString()}, true),
                       set_config('app.current_workspace_id', {asking.WorkspaceId.ToString()}, true), set_config('app.request_scope', 'app', true)
                """);
            var clock = FakeDateTimeProvider.WithFixedTime(DateTimeOffset.UtcNow);
            var facts = new BillingCapabilityFactsProvider(context, new BillingUsageReader(context), new BillingLimitResolver(
                context, clock, new BillingPlanResolver(context, clock, new BillingPlanCatalogReader(context))));
            var fact = await facts.GetCapabilityAsync(
                _b.AccountId, _b.WorkspaceId, BillingCapabilityCode.AutomationRule, 0, CancellationToken.None);
            return fact?.Limit;
        }

        (await LimitOfBAsync(_b)).Should().Be(777);
        await FluentActions.Awaiting(() => LimitOfBAsync(_a))
            .Should().ThrowAsync<Notrelix.Application.Common.Exceptions.BillingUnavailableException>("B's use and grant are not A's to read");
    }

    private static async Task<List<string>> ColumnAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync()) values.Add(reader.GetString(0));
        return values;
    }

    [Fact]
    public async Task EveryBillingTable_IsNamedHere_AndHasRowSecurityUnlessItIsTheCatalogue()
    {
        var tables = await ColumnAsync(
            _fixture.OwnerConnectionString, "SELECT tablename::text FROM pg_tables WHERE schemaname = 'billing'");

        tables.Should().BeEquivalentTo(AccountTables.Concat(Catalogue).Concat(Others));

        var unprotected = await ColumnAsync(
            _fixture.OwnerConnectionString,
            "SELECT relname::text FROM pg_class WHERE relnamespace = 'billing'::regnamespace AND relkind IN ('r', 'p') AND NOT relrowsecurity");
        unprotected.Should().BeSubsetOf(Catalogue);
    }

    [Theory]
    [InlineData("billing_customers")]
    [InlineData("subscriptions")]
    [InlineData("invoices")]
    [InlineData("invoice_line_items")]
    [InlineData("payment_methods")]
    [InlineData("entitlements")]
    [InlineData("billing_operations")]
    [InlineData("workspace_feature_usages")]
    public async Task ARequestOfOneAccount_ReadsNoRowOfAnother_WhileTheWorkerReadsBoth(string table)
    {
        var owner = table == "invoice_line_items"
            ? "(SELECT i.account_id FROM billing.invoices i WHERE i.id = t.invoice_id)"
            : "t.account_id";
        var ofB = $"SELECT count(*) FROM billing.{table} t WHERE {owner} = '{_b.AccountId}'";
        ((long)(await ColumnOfOwnerAsync(ofB))!).Should().BeGreaterThan(0, "the row of B exists");
        (await ReadOrRefusedAsync(ofB)).Should().BeOneOf(0L, null);

        await using var connection = new NpgsqlConnection(_fixture.WorkerConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand(
            "SELECT set_config('app.request_scope', 'system', true)", connection, transaction);
        await command.ExecuteNonQueryAsync();
        command.CommandText = $"SELECT count(DISTINCT {owner}) FROM billing.{table} t";
        ((long)(await command.ExecuteScalarAsync())!).Should().Be(2, "the worker applies events of every account");
    }

    [Fact]
    public async Task TheApplicationLogin_WritesOnlyWhatARequestConsumes()
    {
        var granted = await ColumnAsync(
            _fixture.OwnerConnectionString,
            """
            SELECT t.tablename || ' ' || p.privilege
              FROM pg_tables t
             CROSS JOIN (VALUES ('INSERT'), ('UPDATE'), ('DELETE'), ('TRUNCATE')) AS p(privilege)
             WHERE t.schemaname = 'billing' AND has_table_privilege('notrelix_app', format('billing.%I', t.tablename), p.privilege)
            """);

        granted.Should().BeEquivalentTo(
            ["feature_usage_ledger INSERT", "workspace_feature_usages INSERT", "workspace_feature_usages UPDATE", "workspace_feature_usages DELETE"],
            "a request records what it consumes (the ledger is append-only); all else is the platform's and the worker's");
    }

    [Fact]
    public async Task ARequestOfOneAccount_CannotChangeWhatAnotherConsumed()
    {
        var ofB = $"WHERE account_id = '{_b.AccountId}'";

        (await AsRequestOfAAsync(
            $"WITH changed AS (UPDATE billing.workspace_feature_usages SET current_usage = 0 {ofB} RETURNING 1) SELECT count(*) FROM changed"))
            .Should().Be(0L);
        (await AsRequestOfAAsync(
            $"WITH gone AS (DELETE FROM billing.workspace_feature_usages {ofB} RETURNING 1) SELECT count(*) FROM gone"))
            .Should().Be(0L);
    }

    private async Task<object?> ColumnOfOwnerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }

    /// <summary>The count, or null when the login may not read the table at all.</summary>
    private async Task<object?> ReadOrRefusedAsync(string sql)
    {
        try
        {
            return await AsRequestOfAAsync(sql);
        }
        catch (PostgresException refused) when (refused.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            return null;
        }
    }
}
