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
        await ExecuteAsAppAsync("SELECT * FROM ops.store_billing_customer(@a, 'cus_mine', now())", ("a", mine.AccountId));
        await ExecuteAsAppAsync("SELECT * FROM ops.store_billing_customer(@a, 'cus_other', now())", ("a", other.AccountId));

        // Without a session scope the application login sees no customer row at all.
        (await ScalarAsync<long>(_fixture.AppConnectionString, "SELECT count(*) FROM billing.billing_customers")).Should().Be(0);

        // Inside the scope of one account, its own customer is visible and the other account's is not.
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var scope = new NpgsqlCommand(
            "SELECT set_config('app.request_scope', 'app', true), set_config('app.current_user_id', @u, true), " +
            "set_config('app.current_account_id', @a, true), set_config('app.current_workspace_id', @w, true)", connection, transaction))
        {
            scope.Parameters.AddWithValue("u", mine.User.Id.ToString());
            scope.Parameters.AddWithValue("a", mine.AccountId.ToString());
            scope.Parameters.AddWithValue("w", mine.WorkspaceId.ToString());
            await scope.ExecuteNonQueryAsync();
        }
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
        await transaction.CommitAsync();

        ownRows.Should().Be(1, "the positive control: the account's own customer is visible in its scope");
        otherRows.Should().Be(0, "another account's customer is never visible");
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

        var first = await StoreCustomerAsAppAsync(tenant.AccountId, "cus_first");
        var second = await StoreCustomerAsAppAsync(tenant.AccountId, "cus_second");

        first.Should().Be(("cus_first", true));
        second.Should().Be(("cus_first", false), "the stored reference is answered; the new one is not written");
        (await CustomerCountAsync(tenant.AccountId)).Should().Be(1);
        (await AuditCountAsync(tenant.AccountId)).Should().Be(1, "the creation is audited once");
    }

    [Fact]
    public async Task StoreBillingCustomer_ForAnUnknownAccount_RaisesAndWritesNothing()
    {
        var unknown = Guid.NewGuid();
        var act = () => ExecuteAsAppAsync("SELECT * FROM ops.store_billing_customer(@a, 'cus_ghost', now())", ("a", unknown));

        (await act.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("P0002");
        (await CustomerCountAsync(unknown)).Should().Be(0);
    }

    [Fact]
    public async Task FindBillingCustomer_ReportsAMissingAccount_AndAnAccountWithoutACustomer()
    {
        var tenant = await AppRoleTenants.SeedAsync(_fixture, "bounded-find@example.com", "BoundedFind", "hash");

        var none = await FindCustomerAsAppAsync(tenant.AccountId);
        none.Should().Be((true, null));
        var missing = await FindCustomerAsAppAsync(Guid.NewGuid());
        missing.Should().Be((false, null));
    }

    private async Task<(string Reference, bool Created)> StoreCustomerAsAppAsync(Guid accountId, string reference)
    {
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT provider_customer_id, created FROM ops.store_billing_customer(@a, @r, now())", connection);
        command.Parameters.AddWithValue("a", accountId);
        command.Parameters.AddWithValue("r", reference);
        await using var reader = await command.ExecuteReaderAsync();
        (await reader.ReadAsync()).Should().BeTrue();
        return (reader.GetString(0), reader.GetBoolean(1));
    }

    private async Task<(bool Exists, string? Reference)> FindCustomerAsAppAsync(Guid accountId)
    {
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT account_exists, provider_customer_id FROM ops.find_billing_customer(@a)", connection);
        command.Parameters.AddWithValue("a", accountId);
        await using var reader = await command.ExecuteReaderAsync();
        (await reader.ReadAsync()).Should().BeTrue();
        return (reader.GetBoolean(0), reader.IsDBNull(1) ? null : reader.GetString(1));
    }
}
