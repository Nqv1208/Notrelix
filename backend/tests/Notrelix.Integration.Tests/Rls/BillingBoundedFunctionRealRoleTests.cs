using Npgsql;
using Notrelix.Integration.Tests.Containers;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The three owner-defined billing functions (migration 040) on the real application login. The login executes exactly these
/// functions for billing writes and reads, cannot write the billing tables or read another account's customer row directly,
/// and a second delivery of the same provider event id changes nothing. Catalog checks run as the owner.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingBoundedFunctionRealRoleTests : IAsyncLifetime
{
    private const string ReceiptFunction = "ops.record_billing_webhook_receipt(uuid,text,text,text,text,text,jsonb,timestamptz,timestamptz)";
    private const string FindFunction = "ops.find_billing_customer(uuid)";
    private const string StoreFunction = "ops.store_billing_customer(uuid,text,timestamptz)";

    private readonly AppRoleTestContainer _fixture;

    public BillingBoundedFunctionRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync() => await _fixture.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static string Body(string eventId, string type = "invoice.paid") =>
        $"{{\"id\":\"{eventId}\",\"type\":\"{type}\",\"created\":1799683190,\"data\":{{\"object\":{{\"id\":\"in_bounded_1\"}}}}}}";

    private async Task<T> ScalarAsync<T>(string connectionString, string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private async Task ExecuteAsAppAsync(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<string> RecordReceiptAsAppAsync(string eventId, string type = "InvoicePaid", string status = "Received")
    {
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT ops.record_billing_webhook_receipt(@id, @event, 'invoice.paid', @type, @status, 'in_bounded_1', @raw::jsonb, now(), now())",
            connection);
        command.Parameters.AddWithValue("id", Guid.NewGuid());
        command.Parameters.AddWithValue("event", eventId);
        command.Parameters.AddWithValue("type", type);
        command.Parameters.AddWithValue("status", status);
        command.Parameters.AddWithValue("raw", Body(eventId));
        return (string)(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> ReceiptCountAsync(string eventId) => await ScalarAsync<long>(
        _fixture.OwnerConnectionString,
        "SELECT count(*) FROM billing.billing_events WHERE provider_event_id = @id",
        ("id", eventId));

    private async Task<long> CustomerCountAsync(Guid accountId) => await ScalarAsync<long>(
        _fixture.OwnerConnectionString,
        "SELECT count(*) FROM billing.billing_customers WHERE account_id = @a",
        ("a", accountId));

    private async Task<long> AuditCountAsync(Guid accountId) => await ScalarAsync<long>(
        _fixture.OwnerConnectionString,
        "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = 'BillingCustomerCreated'",
        ("a", accountId));

    [Fact]
    public async Task TheApplicationLogin_ExecutesTheThreeBillingFunctions_AndTheWorkerLoginNone()
    {
        foreach (var function in new[] { ReceiptFunction, FindFunction, StoreFunction })
        {
            (await ScalarAsync<bool>(_fixture.AppConnectionString, "SELECT has_function_privilege(current_user, @f, 'EXECUTE')", ("f", function)))
                .Should().BeTrue($"the application login executes {function}");
            (await ScalarAsync<bool>(_fixture.OwnerConnectionString, "SELECT has_function_privilege('notrelix_worker', @f, 'EXECUTE')", ("f", function)))
                .Should().BeFalse("the worker login is not granted the billing functions");
            (await ScalarAsync<bool>(_fixture.OwnerConnectionString,
                "SELECT EXISTS (SELECT 1 FROM pg_proc p, unnest(p.proacl) a WHERE p.oid = CAST(@f AS regprocedure) AND a::text LIKE '=%')",
                ("f", function)))
                .Should().BeFalse($"{function} is not executable by PUBLIC");
        }
    }

    [Fact]
    public async Task TheApplicationLogin_CannotWriteTheBillingTablesDirectly()
    {
        (await ScalarAsync<bool>(_fixture.OwnerConnectionString, "SELECT has_table_privilege('notrelix_app', 'billing.billing_events', 'INSERT')"))
            .Should().BeFalse();
        (await ScalarAsync<bool>(_fixture.OwnerConnectionString, "SELECT has_table_privilege('notrelix_app', 'billing.billing_customers', 'INSERT')"))
            .Should().BeFalse();
        (await ScalarAsync<bool>(_fixture.OwnerConnectionString, "SELECT has_table_privilege('notrelix_app', 'billing.billing_customers', 'UPDATE')"))
            .Should().BeFalse();

        var tenant = await AppRoleTenants.SeedAsync(_fixture, "bounded-denied@example.com", "BoundedDenied", "hash");

        var insertEvent = () => ExecuteAsAppAsync(
            "INSERT INTO billing.billing_events (id, provider_event_id, provider_event_type, type, status, raw_data, provider_created_at, received_at, created_at, version) " +
            "VALUES (gen_random_uuid(), 'evt_direct', 'invoice.paid', 'InvoicePaid', 'Received', '{}'::jsonb, now(), now(), now(), 1)");
        (await insertEvent.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("42501");

        var insertCustomer = () => ExecuteAsAppAsync(
            "INSERT INTO billing.billing_customers (id, account_id, provider_customer_id, status, created_at, version) " +
            "VALUES (gen_random_uuid(), @a, 'cus_direct', 'Active', now(), 1)", ("a", tenant.AccountId));
        (await insertCustomer.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("42501");

        var updateCustomer = () => ExecuteAsAppAsync("UPDATE billing.billing_customers SET status = 'Suspended'");
        (await updateCustomer.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("42501");

        var deleteCustomer = () => ExecuteAsAppAsync("DELETE FROM billing.billing_customers");
        (await deleteCustomer.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("42501");
    }

    [Fact]
    public async Task TheApplicationLogin_ReadsNoOtherAccountsCustomer_ButItsOwn()
    {
        var mine = await AppRoleTenants.SeedAsync(_fixture, "bounded-mine@example.com", "BoundedMine", "hash");
        var other = await AppRoleTenants.SeedAsync(_fixture, "bounded-other@example.com", "BoundedOther", "hash");
        (await StoreAsync(mine.AccountId, mine.AccountId, "cus_mine")).Should().Be(("cus_mine", true));
        (await StoreAsync(other.AccountId, other.AccountId, "cus_other")).Should().Be(("cus_other", true));

        // Without a session scope the application login sees no customer row at all.
        (await ScalarAsync<long>(_fixture.AppConnectionString, "SELECT count(*) FROM billing.billing_customers")).Should().Be(0);

        // Inside the scope of one account, its own customer is visible and the other account's is not.
        var counts = await InScopeAsync(mine.AccountId, async (connection, transaction) =>
        {
            long ownRows, otherRows;
            await using (var own = new NpgsqlCommand("SELECT count(*) FROM billing.billing_customers WHERE account_id = @a", connection, transaction))
            {
                own.Parameters.AddWithValue("a", mine.AccountId);
                ownRows = (long)(await own.ExecuteScalarAsync())!;
            }
            await using (var foreign = new NpgsqlCommand("SELECT count(*) FROM billing.billing_customers WHERE account_id = @a", connection, transaction))
            {
                foreign.Parameters.AddWithValue("a", other.AccountId);
                otherRows = (long)(await foreign.ExecuteScalarAsync())!;
            }
            return (ownRows, otherRows);
        }, mine);

        counts.ownRows.Should().Be(1, "the positive control: the account's own customer is visible in its scope");
        counts.otherRows.Should().Be(0, "another account's customer is never visible");
    }

    [Fact]
    public async Task ASecondDelivery_OfTheSameProviderEventId_IsHarmless()
    {
        (await RecordReceiptAsAppAsync("evt_bounded_twice")).Should().Be("Stored");
        (await RecordReceiptAsAppAsync("evt_bounded_twice")).Should().Be("Duplicate");

        (await ReceiptCountAsync("evt_bounded_twice")).Should().Be(1);
        (await ScalarAsync<string>(_fixture.OwnerConnectionString,
            "SELECT status FROM billing.billing_events WHERE provider_event_id = 'evt_bounded_twice'")).Should().Be("Received");
    }

    [Fact]
    public async Task AnUnmappedEvent_IsStoredIgnored_AndAMismatchedStatusIsRefused()
    {
        (await RecordReceiptAsAppAsync("evt_bounded_unmapped", "Unmapped", "Ignored")).Should().Be("Stored");
        (await ScalarAsync<string>(_fixture.OwnerConnectionString,
            "SELECT type || '/' || status FROM billing.billing_events WHERE provider_event_id = 'evt_bounded_unmapped'"))
            .Should().Be("Unmapped/Ignored");

        var mismatched = () => RecordReceiptAsAppAsync("evt_bounded_mismatch", "InvoicePaid", "Ignored");
        (await mismatched.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("22023");
        (await ReceiptCountAsync("evt_bounded_mismatch")).Should().Be(0);

        var unknownType = () => RecordReceiptAsAppAsync("evt_bounded_bogus", "SomethingElse", "Received");
        (await unknownType.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("22023");
    }

    [Fact]
    public async Task StoreBillingCustomer_CreatesOnce_AndAnswersTheStoredReference()
    {
        var tenant = await AppRoleTenants.SeedAsync(_fixture, "bounded-once@example.com", "BoundedOnce", "hash");

        var first = await StoreAsync(tenant.AccountId, tenant.AccountId, "cus_first");
        var second = await StoreAsync(tenant.AccountId, tenant.AccountId, "cus_second");

        first.Should().Be(("cus_first", true));
        second.Should().Be(("cus_first", false), "the stored reference is answered; the new one is not written");
        (await CustomerCountAsync(tenant.AccountId)).Should().Be(1);
        (await AuditCountAsync(tenant.AccountId)).Should().Be(1, "the creation is audited once");
    }

    [Fact]
    public async Task FindBillingCustomer_InItsOwnScope_ReturnsTheStoredReference()
    {
        var tenant = await AppRoleTenants.SeedAsync(_fixture, "bounded-own-find@example.com", "BoundedOwnFind", "hash");
        await StoreAsync(tenant.AccountId, tenant.AccountId, "cus_own");

        (await FindAsync(tenant.AccountId, tenant.AccountId)).Should().Be((true, "cus_own"));
    }

    [Fact]
    public async Task StoreBillingCustomer_ForAnUnknownAccount_RaisesAndWritesNothing()
    {
        var unknown = Guid.NewGuid();
        var act = () => StoreAsync(unknown, unknown, "cus_ghost");

        (await act.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("P0002");
        (await CustomerCountAsync(unknown)).Should().Be(0);
    }

    [Fact]
    public async Task FindBillingCustomer_ReportsAMissingAccount_AndAnAccountWithoutACustomer()
    {
        var tenant = await AppRoleTenants.SeedAsync(_fixture, "bounded-find@example.com", "BoundedFind", "hash");

        (await FindAsync(tenant.AccountId, tenant.AccountId)).Should().Be((true, null));

        // A scope that names an account which does not exist: the function reports it missing and writes nothing.
        var missing = Guid.NewGuid();
        (await FindAsync(missing, missing)).Should().Be((false, null));
    }

    [Fact]
    public async Task FindAndStore_ForAnotherAccount_RaiseInsufficientPrivilege_AndDiscloseNothing()
    {
        var mine = await AppRoleTenants.SeedAsync(_fixture, "bounded-cross-mine@example.com", "BoundedCrossMine", "hash");
        var other = await AppRoleTenants.SeedAsync(_fixture, "bounded-cross-other@example.com", "BoundedCrossOther", "hash");
        await StoreAsync(other.AccountId, other.AccountId, "cus_other_secret");
        var unknown = Guid.NewGuid();

        var findOther = await Record(() => FindAsync(mine.AccountId, other.AccountId));
        var findUnknown = await Record(() => FindAsync(mine.AccountId, unknown));
        var storeOther = await Record(() => StoreAsync(mine.AccountId, other.AccountId, "cus_injected"));
        var storeUnknown = await Record(() => StoreAsync(mine.AccountId, unknown, "cus_injected_unknown"));

        foreach (var error in new[] { findOther, findUnknown, storeOther, storeUnknown })
        {
            error.SqlState.Should().Be("42501");
            error.Message.Should().NotContain(other.AccountId.ToString());
            error.Message.Should().NotContain(unknown.ToString());
            error.Message.Should().NotContain("cus_other_secret");
        }
        findUnknown.Message.Should().Be(findOther.Message, "an existing and a non-existing account answer the same");
        storeUnknown.Message.Should().Be(storeOther.Message, "an existing and a non-existing account answer the same");

        (await CustomerCountAsync(other.AccountId)).Should().Be(1, "the other account keeps its only customer");
        (await ScalarAsync<string>(_fixture.OwnerConnectionString,
            "SELECT provider_customer_id FROM billing.billing_customers WHERE account_id = @a", ("a", other.AccountId)))
            .Should().Be("cus_other_secret");
        (await CustomerCountAsync(unknown)).Should().Be(0);
    }

    [Fact]
    public async Task FindAndStore_WithoutAnyScope_RaiseInsufficientPrivilege_AndWriteNothing()
    {
        var tenant = await AppRoleTenants.SeedAsync(_fixture, "bounded-noscope@example.com", "BoundedNoScope", "hash");

        var find = await Record(() => FindAsync(null, tenant.AccountId));
        find.SqlState.Should().Be("42501");

        var store = await Record(() => StoreAsync(null, tenant.AccountId, "cus_noscope"));
        store.SqlState.Should().Be("42501");

        (await CustomerCountAsync(tenant.AccountId)).Should().Be(0);
    }

    private static async Task<PostgresException> Record<T>(Func<Task<T>> act)
    {
        try
        {
            await act();
        }
        catch (PostgresException ex)
        {
            return ex;
        }
        throw new InvalidOperationException("The call was expected to raise a PostgresException.");
    }

    /// <summary>
    /// Runs one action on an application-login connection in a transaction. A non-null account enters the
    /// request scope of that account (app scope, current account), transaction-local as the request code sets it.
    /// </summary>
    private async Task<T> InScopeAsync<T>(
        Guid? accountId, Func<NpgsqlConnection, NpgsqlTransaction, Task<T>> action, AppRoleTenant? tenant = null)
    {
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        if (accountId is { } account)
        {
            await using var scope = new NpgsqlCommand(
                "SELECT set_config('app.request_scope', 'app', true), set_config('app.current_account_id', @a, true)",
                connection, transaction);
            scope.Parameters.AddWithValue("a", account.ToString());
            await scope.ExecuteNonQueryAsync();
        }
        if (tenant is not null)
        {
            // The row policies of the account read the user and the workspace as well as the account.
            await using var more = new NpgsqlCommand(
                "SELECT set_config('app.current_user_id', @u, true), set_config('app.current_workspace_id', @w, true)",
                connection, transaction);
            more.Parameters.AddWithValue("u", tenant.User.Id.ToString());
            more.Parameters.AddWithValue("w", tenant.WorkspaceId.ToString());
            await more.ExecuteNonQueryAsync();
        }
        var result = await action(connection, transaction);
        await transaction.CommitAsync();
        return result;
    }

    private Task<(string Reference, bool Created)> StoreAsync(Guid? scope, Guid accountId, string reference) =>
        InScopeAsync(scope, async (connection, transaction) =>
        {
            await using var command = new NpgsqlCommand(
                "SELECT provider_customer_id, created FROM ops.store_billing_customer(@a, @r, now())", connection, transaction);
            command.Parameters.AddWithValue("a", accountId);
            command.Parameters.AddWithValue("r", reference);
            await using var reader = await command.ExecuteReaderAsync();
            (await reader.ReadAsync()).Should().BeTrue();
            return (reader.GetString(0), reader.GetBoolean(1));
        });

    private Task<(bool Exists, string? Reference)> FindAsync(Guid? scope, Guid accountId) =>
        InScopeAsync(scope, async (connection, transaction) =>
        {
            await using var command = new NpgsqlCommand(
                "SELECT account_exists, provider_customer_id FROM ops.find_billing_customer(@a)", connection, transaction);
            command.Parameters.AddWithValue("a", accountId);
            await using var reader = await command.ExecuteReaderAsync();
            (await reader.ReadAsync()).Should().BeTrue();
            return (reader.GetBoolean(0), reader.IsDBNull(1) ? null : reader.GetString(1));
        });
}
