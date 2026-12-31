using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Governance.Roles;
using Notrelix.Application.Features.Billing.PaymentMethods;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Billing;
using Notrelix.Infrastructure.Data;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The payment method functions (migration 050) on the real application login, and the notice worker on the worker login.
/// The login cannot write the table; the functions store a method once, keep exactly one default (also under concurrent
/// changes), refuse to remove the last method of a paid plan, refuse another account's or person's scope, and keep a removed
/// row as history. The worker warns the Owner of the card's workspace once per period.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingPaymentMethodRealRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;

    public BillingPaymentMethodRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "pm-a@example.com", "PmA", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "pm-b@example.com", "PmB", "hash");
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _a);
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _b);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<T> InScopeAsync<T>(AppRoleTenant? tenant, Func<NpgsqlConnection, NpgsqlTransaction, Task<T>> action)
    {
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        if (tenant is not null)
        {
            await using var scope = new NpgsqlCommand(
                "SELECT set_config('app.request_scope', 'app', true), set_config('app.current_account_id', @a, true), " +
                "set_config('app.current_user_id', @u, true), set_config('app.current_workspace_id', @w, true)",
                connection, transaction);
            scope.Parameters.AddWithValue("a", tenant.AccountId.ToString());
            scope.Parameters.AddWithValue("u", tenant.User.Id.ToString());
            scope.Parameters.AddWithValue("w", tenant.WorkspaceId.ToString());
            await scope.ExecuteNonQueryAsync();
        }
        var result = await action(connection, transaction);
        await transaction.CommitAsync();
        return result;
    }

    private async Task<long> OwnerScalarAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private Task<(Guid Id, bool Created, bool IsDefault)> RecordAsync(
        AppRoleTenant? scope, AppRoleTenant target, string method, string last4 = "4821", int month = 8, int year = 2028) =>
        InScopeAsync(scope, async (c, t) =>
        {
            await using var command = new NpgsqlCommand(
                "SELECT id, created, is_default FROM ops.record_payment_method(@a, @w, @u, 'Stripe', @m, 'visa', @l, @mo, @y, now())", c, t);
            command.Parameters.AddWithValue("a", target.AccountId);
            command.Parameters.AddWithValue("w", target.WorkspaceId);
            command.Parameters.AddWithValue("u", target.User.Id);
            command.Parameters.AddWithValue("m", method);
            command.Parameters.AddWithValue("l", last4);
            command.Parameters.AddWithValue("mo", month);
            command.Parameters.AddWithValue("y", year);
            await using var reader = await command.ExecuteReaderAsync();
            (await reader.ReadAsync()).Should().BeTrue();
            return (reader.GetGuid(0), reader.GetBoolean(1), reader.GetBoolean(2));
        });

    private Task<(string Outcome, string? Provider)> SetDefaultAsync(AppRoleTenant tenant, Guid method, long? expected = null) =>
        InScopeAsync(tenant, async (c, t) =>
        {
            await using var command = new NpgsqlCommand(
                "SELECT outcome, provider_method_id FROM ops.set_default_payment_method(@a, @w, @u, @m, @e, now())", c, t);
            command.Parameters.AddWithValue("a", tenant.AccountId);
            command.Parameters.AddWithValue("w", tenant.WorkspaceId);
            command.Parameters.AddWithValue("u", tenant.User.Id);
            command.Parameters.AddWithValue("m", method);
            command.Parameters.AddWithValue("e", (object?)expected ?? DBNull.Value);
            await using var reader = await command.ExecuteReaderAsync();
            (await reader.ReadAsync()).Should().BeTrue();
            return (reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1));
        });

    private Task<(string Outcome, string? Provider, string? NextDefault)> RemoveAsync(AppRoleTenant tenant, Guid method) =>
        InScopeAsync(tenant, async (c, t) =>
        {
            await using var command = new NpgsqlCommand(
                "SELECT outcome, provider_method_id, new_default_provider_method_id FROM ops.remove_payment_method(@a, @w, @u, @m, now())", c, t);
            command.Parameters.AddWithValue("a", tenant.AccountId);
            command.Parameters.AddWithValue("w", tenant.WorkspaceId);
            command.Parameters.AddWithValue("u", tenant.User.Id);
            command.Parameters.AddWithValue("m", method);
            await using var reader = await command.ExecuteReaderAsync();
            (await reader.ReadAsync()).Should().BeTrue();
            return (reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2));
        });

    private Task<List<(Guid Id, bool IsDefault, string Last4)>> ListAsync(AppRoleTenant tenant) =>
        InScopeAsync(tenant, async (c, t) =>
        {
            await using var command = new NpgsqlCommand("SELECT id, is_default, last4 FROM ops.list_payment_methods(@a, @w)", c, t);
            command.Parameters.AddWithValue("a", tenant.AccountId);
            command.Parameters.AddWithValue("w", tenant.WorkspaceId);
            var rows = new List<(Guid, bool, string)>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync()) rows.Add((reader.GetGuid(0), reader.GetBoolean(1), reader.GetString(2)));
            return rows;
        });

    private static async Task<PostgresException> Record(Func<Task> act)
    {
        try { await act(); }
        catch (PostgresException ex) { return ex; }
        throw new InvalidOperationException("The call did not raise.");
    }

    [Fact]
    public async Task TheApplicationLogin_ExecutesTheFunctions_AndCannotWriteTheTable()
    {
        foreach (var f in new[]
                 {
                     "ops.list_payment_methods(uuid,uuid)",
                     "ops.record_payment_method(uuid,uuid,uuid,text,text,text,text,integer,integer,timestamptz)",
                     "ops.set_default_payment_method(uuid,uuid,uuid,uuid,bigint,timestamptz)",
                     "ops.remove_payment_method(uuid,uuid,uuid,uuid,timestamptz)",
                 })
        {
            (await OwnerScalarAsync("SELECT CASE WHEN has_function_privilege('notrelix_app', @f, 'EXECUTE') THEN 1 ELSE 0 END", ("f", f))).Should().Be(1, f);
            (await OwnerScalarAsync("SELECT CASE WHEN has_function_privilege('notrelix_worker', @f, 'EXECUTE') THEN 1 ELSE 0 END", ("f", f))).Should().Be(0, f);
        }

        foreach (var privilege in new[] { "INSERT", "UPDATE", "DELETE" })
            (await OwnerScalarAsync($"SELECT CASE WHEN has_table_privilege('notrelix_app', 'billing.payment_methods', '{privilege}') THEN 1 ELSE 0 END"))
                .Should().Be(0, privilege);
    }

    [Fact]
    public async Task TheFirstCardIsTheDefault_ARepeatStoresNothing_AndALaterCardIsNot()
    {
        var first = await RecordAsync(_a, _a, "pm_test_one", "4821");
        var repeat = await RecordAsync(_a, _a, "pm_test_one", "4821");
        var second = await RecordAsync(_a, _a, "pm_test_two", "4444");

        first.Should().Match<(Guid, bool, bool)>(r => r.Item2 && r.Item3);
        repeat.Should().Be((first.Id, false, true));
        second.Should().Match<(Guid, bool, bool)>(r => r.Item2 && !r.Item3);
        var rows = await ListAsync(_a);
        rows.Select(r => r.Last4).Should().Equal("4821", "4444");
        rows.Count(r => r.IsDefault).Should().Be(1);
    }

    [Fact]
    public async Task AnInvalidCardFact_IsRefused_AndOnlySafeColumnsExist()
    {
        var badLast4 = await Record(() => RecordAsync(_a, _a, "pm_test_bad", last4: "42424242"));
        var badMonth = await Record(() => RecordAsync(_a, _a, "pm_test_bad", month: 13));
        var badReference = await Record(() => RecordAsync(_a, _a, "tok_not_a_method"));

        new[] { badLast4, badMonth, badReference }.Should().OnlyContain(e => e.SqlState == "22023");
        (await OwnerScalarAsync("SELECT count(*) FROM billing.payment_methods WHERE account_id = @a", ("a", _a.AccountId))).Should().Be(0);
        (await OwnerScalarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'billing' AND table_name = 'payment_methods' " +
            "AND (column_name LIKE '%number%' OR column_name LIKE '%cvc%' OR column_name LIKE '%pan%' OR column_name LIKE '%holder%')"))
            .Should().Be(0, "the table has no column that could hold more than the safe facts");
    }

    [Fact]
    public async Task SettingTheDefault_LeavesExactlyOne_ARepeatIsANoOp_AndAStaleVersionIsAConflict()
    {
        var one = await RecordAsync(_a, _a, "pm_test_one");
        var two = await RecordAsync(_a, _a, "pm_test_two", "4444");

        (await SetDefaultAsync(_a, two.Id, expected: 99)).Outcome.Should().Be("Conflict");
        (await SetDefaultAsync(_a, two.Id)).Should().Be(("Set", "pm_test_two"));
        (await SetDefaultAsync(_a, two.Id)).Outcome.Should().Be("AlreadyDefault");
        (await SetDefaultAsync(_a, Guid.NewGuid())).Outcome.Should().Be("NotFound");

        var rows = await ListAsync(_a);
        rows.Single(r => r.IsDefault).Id.Should().Be(two.Id);
        rows.Should().Contain(r => r.Id == one.Id && !r.IsDefault);
        // Two cards added and one change of default: the refused, repeated and unknown requests leave no entry.
        (await OwnerScalarAsync(
            "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = 'BillingPaymentMethodChanged' AND actor_user_id = @u",
            ("a", _a.AccountId), ("u", _a.User.Id))).Should().Be(3);
    }

    [Fact]
    public async Task ConcurrentDefaultChanges_LeaveExactlyOneDefault()
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 4; i++) ids.Add((await RecordAsync(_a, _a, $"pm_test_c{i}", $"400{i}")).Id);

        await Task.WhenAll(ids.Select(id => SetDefaultAsync(_a, id)));

        (await ListAsync(_a)).Count(r => r.IsDefault).Should().Be(1);
        (await OwnerScalarAsync(
            "SELECT count(*) FROM billing.payment_methods WHERE account_id = @a AND is_default AND status = 'Active'", ("a", _a.AccountId)))
            .Should().Be(1);
    }

    [Fact]
    public async Task RemovingTheDefault_KeepsTheRowAsHistory_PromotesTheNewestOther_AndAnotherRemovalRepeatsTheAnswer()
    {
        var one = await RecordAsync(_a, _a, "pm_test_one");
        var two = await RecordAsync(_a, _a, "pm_test_two", "4444");

        (await RemoveAsync(_a, one.Id)).Should().Be(("Removed", "pm_test_one", "pm_test_two"));
        (await RemoveAsync(_a, one.Id)).Should().Be(("AlreadyRemoved", "pm_test_one", null));

        (await ListAsync(_a)).Should().ContainSingle().Which.Should().Match<(Guid Id, bool IsDefault, string Last4)>(r => r.Id == two.Id && r.IsDefault);
        (await OwnerScalarAsync("SELECT count(*) FROM billing.payment_methods WHERE id = @i AND status = 'Removed'", ("i", one.Id)))
            .Should().Be(1, "the removed row stays as history");
        (await OwnerScalarAsync(
            "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = 'BillingPaymentMethodChanged' AND actor_user_id = @u",
            ("a", _a.AccountId), ("u", _a.User.Id))).Should().Be(3);
    }

    [Fact]
    public async Task TheOnlyCardOfAPaidPlan_CannotBeRemoved_ButTheOnlyCardOfAFreeAccountCan()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString, new Dictionary<string, string?>
        {
            [BillingLifecycleOptionsSection + ":Enabled"] = "false",
            [BillingEventProcessingOptions.SectionName + ":Enabled"] = "false",
            [PaymentMethodNoticeOptions.SectionName + ":Enabled"] = "false",
        });
        _ = factory.Services; // the host start seeds the plan catalog
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using (var owner = _fixture.CreateOwnerContext(system))
        {
            owner.Subscriptions.Add(Subscription.Create(_a.AccountId, PlanCatalogSeed.ProId, SubscriptionTier.Pro, T0.AddDays(-5), T0.AddDays(25), null, T0.AddDays(-5)));
            await owner.SaveChangesAsync();
        }

        var paid = await RecordAsync(_a, _a, "pm_test_paid");
        var free = await RecordAsync(_b, _b, "pm_test_free");

        (await RemoveAsync(_a, paid.Id)).Outcome.Should().Be("LastPaid");
        (await ListAsync(_a)).Should().ContainSingle(r => r.Id == paid.Id, "nothing changed");
        (await RemoveAsync(_b, free.Id)).Outcome.Should().Be("Removed");
    }

    [Fact]
    public async Task AnotherAccountOrPerson_OrNoScope_IsRefused_AndNeverSeesOrChangesTheCards()
    {
        var mine = await RecordAsync(_a, _a, "pm_test_mine");
        var theirs = await RecordAsync(_b, _b, "pm_test_theirs", "9999");

        var otherAccount = await Record(() => RecordAsync(_a, _b, "pm_test_x"));
        var otherPerson = await Record(() => InScopeAsync(_a, async (c, t) =>
        {
            await using var command = new NpgsqlCommand(
                "SELECT * FROM ops.set_default_payment_method(@a, @w, @u, @m, NULL, now())", c, t);
            command.Parameters.AddWithValue("a", _a.AccountId);
            command.Parameters.AddWithValue("w", _a.WorkspaceId);
            command.Parameters.AddWithValue("u", _b.User.Id);
            command.Parameters.AddWithValue("m", mine.Id);
            await command.ExecuteNonQueryAsync();
            return 0;
        }));
        var noScope = await Record(() => RecordAsync(null, _a, "pm_test_y"));
        var list = await Record(() => InScopeAsync(_a, async (c, t) =>
        {
            await using var command = new NpgsqlCommand("SELECT * FROM ops.list_payment_methods(@a, @w)", c, t);
            command.Parameters.AddWithValue("a", _b.AccountId);
            command.Parameters.AddWithValue("w", _b.WorkspaceId);
            await command.ExecuteNonQueryAsync();
            return 0;
        }));

        new[] { otherAccount, otherPerson, noScope, list }.Should().OnlyContain(e => e.SqlState == "42501");
        // Another account's card is not found, never "forbidden": nothing about it is disclosed.
        (await SetDefaultAsync(_a, theirs.Id)).Outcome.Should().Be("NotFound");
        (await RemoveAsync(_a, theirs.Id)).Outcome.Should().Be("NotFound");
        (await ListAsync(_b)).Should().ContainSingle(r => r.Id == theirs.Id);
        (await OwnerScalarAsync("SELECT count(*) FROM billing.payment_methods WHERE status = 'Active'")).Should().Be(2);
    }

    private const string BillingLifecycleOptionsSection = "Billing:Lifecycle";

    private sealed class MutableClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = now;
    }

    private async Task<long> NoticesAsync(Guid workspaceId) => await OwnerScalarAsync(
        "SELECT count(*) FROM notifications.email_outbox WHERE source_context = 'billing' AND workspace_id = @w", ("w", workspaceId));

    [Fact]
    public async Task TheWorker_WarnsTheBillingManagersOncePerPeriod_AndAgainOnlyWhenThePeriodMovesOn()
    {
        var clock = new MutableClock(T0);
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString, new Dictionary<string, string?>
        {
            [BillingLifecycleOptionsSection + ":Enabled"] = "false",
            [BillingEventProcessingOptions.SectionName + ":Enabled"] = "false",
            [PaymentMethodNoticeOptions.SectionName + ":Enabled"] = "false",
        }).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDateTimeProvider>();
            services.AddSingleton<IDateTimeProvider>(clock);
        }));

        async Task<PaymentMethodNoticeSummary> PassAsync()
        {
            await using var scope = factory.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<PaymentMethodNoticeRunner>().RunOnceAsync(100, CancellationToken.None);
        }

        // Beside the Owner: a member whose role manages billing is told, one whose role only reads it and a plain member are not.
        await using (var db = _fixture.CreateOwnerContext(SystemTenant()))
        {
            foreach (var (name, action) in new[] { ("manages", "ManageBilling"), ("reads", "ViewBilling"), ("plain", null) })
            {
                var person = User.Create($"notice-{name}@example.com", name, "hash", T0, hasPasswordCredential: true);
                db.Users.Add(person);
                db.WorkspaceMembers.Add(WorkspaceMember.Create(_a.AccountId, _a.WorkspaceId, person.Id, WorkspaceRole.Member, _a.User.Id, T0));
                if (action is null) continue;
                var role = CustomRole.Create(_a.AccountId, name, null, CustomRoleBase.Member, [action], [], _a.User.Id, T0);
                db.CustomRoles.Add(role);
                db.MemberRoleAssignments.Add(MemberRoleAssignment.Create(_a.AccountId, _a.WorkspaceId, person.Id, role.Id, T0));
            }

            await db.SaveChangesAsync();
        }

        // A card that expires next month (January 2027) and one that is far from it.
        await RecordAsync(_a, _a, "pm_test_soon", "4821", month: 1, year: 2027);
        await RecordAsync(_b, _b, "pm_test_far", "4444", month: 8, year: 2028);

        (await PassAsync()).Sent.Should().Be(1);
        (await PassAsync()).Sent.Should().Be(0, "the period is claimed on the card");
        (await NoticesAsync(_a.WorkspaceId)).Should().Be(2, "the Owner and the member who manages billing");
        (await NoticesAsync(_b.WorkspaceId)).Should().Be(0);

        clock.UtcNow = new DateTimeOffset(2027, 2, 3, 0, 0, 0, TimeSpan.Zero);
        (await PassAsync()).Sent.Should().Be(1, "the card has expired now: a new period");
        (await NoticesAsync(_a.WorkspaceId)).Should().Be(4);
        (await OwnerScalarAsync(
                "SELECT count(*) FROM notifications.notification_items WHERE notification_type = 'billing.card.attention' AND workspace_id = @w",
                ("w", _a.WorkspaceId)))
            .Should().Be(4, "each email has its Inbox notice, once");
    }

    private static FakeCurrentTenantContext SystemTenant()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        return system;
    }
}
