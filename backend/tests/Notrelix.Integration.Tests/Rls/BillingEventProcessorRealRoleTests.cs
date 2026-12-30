using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.API;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Events;
using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Application.Features.Billing.Plans.Queries.GetWorkspaceBillingPlan;
using Notrelix.Domain.Billing.BillingEvents;
using Notrelix.Domain.Billing.Customers;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Billing;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Identity.Services;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The stored-event processor on the real database roles. The worker login applies receipts written through the owner-defined
/// receipt function: a subscription event moves the subscription row and the receipt, out-of-order and unknown-subscription
/// events are superseded and parked, two processors apply one receipt once, and the past-due grace is read back through the plan
/// query. The application login cannot write subscriptions or receipts, and an account sees only its own subscription.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingEventProcessorRealRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private const string CustomerId = "cus_proc_1";

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;

    public BillingEventProcessorRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "billing-proc-a@example.com", "ProcA", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "billing-proc-b@example.com", "ProcB", "hash");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>A clock the test moves by hand; the grace, the back-off and the applied-at times all read it.</summary>
    private sealed class MutableClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = now;
    }

    private sealed record SubscriptionRow(
        string Status,
        string? ProviderSubscriptionId,
        DateTimeOffset PeriodStart,
        DateTimeOffset PeriodEnd,
        DateTimeOffset? PastDueSince,
        string? LastAppliedEventId);

    private sealed record ReceiptRow(string Status, string? Error, int ParkAttempts);

    /// <summary>
    /// The application host on the real roles, with the hosted processing loop off (the passes below drive it) and the clock
    /// replaced by <paramref name="clock"/>.
    /// </summary>
    private WebApplicationFactory<Program> Host(MutableClock clock, string? proPrice = null)
    {
        var settings = new Dictionary<string, string?>
        {
            [BillingEventProcessingOptions.SectionName + ":Enabled"] = "false",
        };
        if (proPrice is not null) settings["Billing:Stripe:Prices:pro"] = proPrice;
        var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString, settings);
        return factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDateTimeProvider>();
            services.AddSingleton<IDateTimeProvider>(clock);
        }));
    }

    /// <summary>One pass of the worker, in a worker scope: the same call the hosted loop makes.</summary>
    private static async Task<BillingEventRunSummary> RunPassAsync(WebApplicationFactory<Program> factory, int batch = 100)
    {
        await using var scope = factory.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BillingEventRunner>().RunOnceAsync(batch, CancellationToken.None);
    }

    /// <summary>Makes the scope the request of the account, as the provisioning suite does; RLS then applies to that account.</summary>
    private static void EnterRequestOfAccount(IServiceScope scope, AppRoleTenant tenant) =>
        ((CurrentTenantContext)scope.ServiceProvider.GetRequiredService<ICurrentTenantContext>())
            .SetAccount(tenant.AccountId, tenant.User.Id);

    /// <summary>Reads the plan the workspace's account is on, through the real plan query handler on the application login.</summary>
    private static async Task<WorkspaceBillingPlanDto> ReadPlanAsync(WebApplicationFactory<Program> factory, AppRoleTenant tenant)
    {
        using var scope = factory.Services.CreateScope();
        EnterRequestOfAccount(scope, tenant);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await scope.ServiceProvider.GetRequiredService<IRlsSessionContext>().ApplyAsync(CancellationToken.None);
        var handler = new GetWorkspaceBillingPlanQueryHandler(
            scope.ServiceProvider.GetRequiredService<BillingPlanResolver>(),
            scope.ServiceProvider.GetRequiredService<BillingPlanCatalogReader>(),
            scope.ServiceProvider.GetRequiredService<ICurrentRequestContext>(),
            scope.ServiceProvider.GetRequiredService<IBillingDbContext>(),
            scope.ServiceProvider.GetRequiredService<IDateTimeProvider>());
        var result = await handler.Handle(new GetWorkspaceBillingPlanQuery(tenant.WorkspaceId), CancellationToken.None);
        await transaction.CommitAsync();
        result.Succeeded.Should().BeTrue();
        return result.Data!;
    }

    /// <summary>Seeds one account-level Pro subscription as the owner, optionally already linked to a provider subscription id.</summary>
    private async Task SeedSubscriptionAsync(AppRoleTenant tenant, DateTimeOffset start, DateTimeOffset end, string? providerSubscriptionId = null)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        var subscription = Subscription.Create(
            tenant.AccountId, PlanCatalogSeed.ProId, SubscriptionTier.Pro, start, end, tenant.User.Id, T0.AddDays(-31));
        if (providerSubscriptionId is not null)
            subscription.LinkProviderSubscription(providerSubscriptionId, null, T0.AddDays(-31));
        owner.BillingCustomers.Add(BillingCustomer.Create(tenant.AccountId, CustomerId, null, T0.AddDays(-31)));
        owner.Subscriptions.Add(subscription);
        await owner.SaveChangesAsync();
    }

    /// <summary>Stores one received provider event through the owner-defined receipt function, the way the webhook does.</summary>
    private async Task RecordReceiptAsync(
        string eventId, string providerType, BillingEventType type, string json, string objectId,
        DateTimeOffset created, DateTimeOffset received)
    {
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT ops.record_billing_webhook_receipt(@id, @event, @providerType, @type, 'Received', @object, @raw::jsonb, @created, @received)",
            connection);
        command.Parameters.AddWithValue("id", Guid.NewGuid());
        command.Parameters.AddWithValue("event", eventId);
        command.Parameters.AddWithValue("providerType", providerType);
        command.Parameters.AddWithValue("type", type.ToString());
        command.Parameters.AddWithValue("object", objectId);
        command.Parameters.AddWithValue("raw", json);
        command.Parameters.AddWithValue("created", created);
        command.Parameters.AddWithValue("received", received);
        (await command.ExecuteScalarAsync())!.ToString().Should().Be("Stored");
    }

    private static string SubscriptionEvent(
        string eventId, string type, DateTimeOffset created, string subscriptionId, string status,
        DateTimeOffset periodStart, DateTimeOffset periodEnd) =>
        JsonSerializer.Serialize(new
        {
            id = eventId,
            type,
            created = created.ToUnixTimeSeconds(),
            data = new
            {
                @object = new
                {
                    @object = "subscription",
                    id = subscriptionId,
                    customer = CustomerId,
                    status,
                    cancel_at_period_end = false,
                    current_period_start = periodStart.ToUnixTimeSeconds(),
                    current_period_end = periodEnd.ToUnixTimeSeconds(),
                },
            },
        });

    private static string PricedSubscriptionEvent(
        string eventId, DateTimeOffset created, string subscriptionId, string status, string priceId,
        DateTimeOffset periodStart, DateTimeOffset periodEnd, string type = "customer.subscription.updated") =>
        JsonSerializer.Serialize(new
        {
            id = eventId,
            type,
            created = created.ToUnixTimeSeconds(),
            data = new
            {
                @object = new
                {
                    @object = "subscription",
                    id = subscriptionId,
                    customer = CustomerId,
                    status,
                    cancel_at_period_end = false,
                    items = new { data = new[] { new { price = new { id = priceId } } } },
                    current_period_start = periodStart.ToUnixTimeSeconds(),
                    current_period_end = periodEnd.ToUnixTimeSeconds(),
                },
            },
        });

    /// <summary>
    /// A new account has no subscription row until the lifecycle pass runs, up to a minute later, and checkout does not wait
    /// for it. A payment event that arrives first is applied to the Free row that pass would have created.
    /// </summary>
    [Fact]
    public async Task TheFirstEventOfAnAccountWithoutASubscriptionRow_IsAppliedAtOnce()
    {
        var clock = new MutableClock(T0);
        using var factory = Host(clock, "price_pro_live");
        await SeedCustomerAsync(_a);
        await RecordReceiptAsync(
            "evt_first_1", "customer.subscription.created", BillingEventType.SubscriptionCreated,
            PricedSubscriptionEvent("evt_first_1", T0, "sub_first_1", "active", "price_pro_live", T0, T0.AddDays(30), "customer.subscription.created"),
            "sub_first_1", T0, T0);

        (await RunPassAsync(factory)).Should().Be(new BillingEventRunSummary(1, 0, 0, 0, 0));

        (await SubscriptionAsync(_a.AccountId)).ProviderSubscriptionId.Should().Be("sub_first_1");
        (await PlanIdOfAsync(_a.AccountId)).Should().Be(PlanCatalogSeed.ProId);
        (await OwnerCountAsync("SELECT count(*) FROM billing.subscriptions WHERE account_id = @a", ("a", _a.AccountId))).Should().Be(1);
        (await OwnerCountAsync("SELECT count(*) FROM billing.subscriptions WHERE account_id = @a", ("a", _b.AccountId)))
            .Should().Be(0, "only the account of the event gets a row");
        (await StartedRecordsAsync(_a.AccountId, except: Guid.Empty)).Should().BeGreaterThan(0, "the row the processor creates is on record");
    }

    [Fact]
    public async Task AnEventForAClosedAccountWithoutASubscriptionRow_CreatesNone_AndIsParked()
    {
        var clock = new MutableClock(T0);
        using var factory = Host(clock);
        await SeedCustomerAsync(_a);
        await OwnerCountAsync(
            "WITH closed AS (UPDATE account.accounts SET status = 'Suspended' WHERE id = @a RETURNING 1) SELECT count(*) FROM closed",
            ("a", _a.AccountId));
        await RecordReceiptAsync(
            "evt_closed_1", "customer.subscription.created", BillingEventType.SubscriptionCreated,
            SubscriptionEvent("evt_closed_1", "customer.subscription.created", T0, "sub_closed_1", "active", T0, T0.AddDays(30)),
            "sub_closed_1", T0, T0);

        (await RunPassAsync(factory)).Should().Be(new BillingEventRunSummary(0, 0, 1, 0, 0));

        (await OwnerCountAsync("SELECT count(*) FROM billing.subscriptions WHERE account_id = @a", ("a", _a.AccountId))).Should().Be(0);
    }

    /// <summary>
    /// The other writer (the lifecycle pass) inserts the Free row after the processor read that there is none: the processor's
    /// insert waits on the unique index, loses when the other commits, and applies the event to the winner's row in the same
    /// unit of work, leaving nothing of its own insert behind.
    /// </summary>
    [Fact]
    public async Task ALostRaceForTheDefaultRow_AppliesTheEventToTheWinnersRow_OnTheSamePass()
    {
        var clock = new MutableClock(T0);
        using var factory = Host(clock, "price_pro_live");
        await SeedCustomerAsync(_a);
        await RecordReceiptAsync(
            "evt_race_1", "customer.subscription.created", BillingEventType.SubscriptionCreated,
            PricedSubscriptionEvent("evt_race_1", T0, "sub_race_1", "active", "price_pro_live", T0, T0.AddDays(30), "customer.subscription.created"),
            "sub_race_1", T0, T0);

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var other = _fixture.CreateOwnerContext(system);
        await using var uncommitted = await other.Database.BeginTransactionAsync();
        var winner = Subscription.Create(
            _a.AccountId, PlanCatalogSeed.FreeId, SubscriptionTier.Free, T0, T0.AddDays(30), null, T0);
        other.Subscriptions.Add(winner);
        await other.SaveChangesAsync();

        var pass = Task.Run(() => RunPassAsync(factory));
        // The processor cannot see the uncommitted row, so it inserts and blocks on the unique index. Commit only then.
        using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60)))
        {
            while (await OwnerCountAsync(
                "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'") == 0)
            {
                pass.IsCompleted.Should().BeFalse("the insert waits for the other writer");
                await Task.Delay(20, limit.Token);
            }
        }

        await uncommitted.CommitAsync();

        (await pass).Should().Be(new BillingEventRunSummary(1, 0, 0, 0, 0));
        (await OwnerCountAsync("SELECT count(*) FROM billing.subscriptions WHERE account_id = @a", ("a", _a.AccountId))).Should().Be(1);
        (await SubscriptionAsync(_a.AccountId)).ProviderSubscriptionId.Should().Be("sub_race_1");
        (await PlanIdOfAsync(_a.AccountId)).Should().Be(PlanCatalogSeed.ProId);
        (await ReceiptAsync("evt_race_1")).Status.Should().Be("Processed");
        (await StartedRecordsAsync(_a.AccountId, except: winner.Id))
            .Should().Be(0, "the losing insert leaves neither an event log nor an outbox row");
    }

    /// <summary>Event log and outbox rows that say a subscription of the account was started, other than <paramref name="except"/>.</summary>
    private Task<long> StartedRecordsAsync(Guid accountId, Guid except) => OwnerCountAsync(
        """
        SELECT (SELECT count(*) FROM events.domain_event_logs l WHERE to_jsonb(l)::text ILIKE '%subscription%started%' AND to_jsonb(l)::text LIKE @a AND to_jsonb(l)::text NOT LIKE @w)
             + (SELECT count(*) FROM messaging.outbox_messages o WHERE to_jsonb(o)::text ILIKE '%subscription%started%' AND to_jsonb(o)::text LIKE @a AND to_jsonb(o)::text NOT LIKE @w)
        """,
        ("a", $"%{accountId}%"), ("w", $"%{except}%"));

    private async Task SeedCustomerAsync(AppRoleTenant tenant)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        owner.BillingCustomers.Add(BillingCustomer.Create(tenant.AccountId, CustomerId, null, T0.AddDays(-1)));
        await owner.SaveChangesAsync();
    }

    private async Task SeedFreeSubscriptionAsync(AppRoleTenant tenant)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        owner.BillingCustomers.Add(BillingCustomer.Create(tenant.AccountId, CustomerId, null, T0.AddDays(-31)));
        owner.Subscriptions.Add(Subscription.Create(
            tenant.AccountId, PlanCatalogSeed.FreeId, SubscriptionTier.Free, T0.AddDays(-5), T0.AddDays(25), tenant.User.Id, T0.AddDays(-5)));
        await owner.SaveChangesAsync();
    }

    private async Task<Guid> PlanIdOfAsync(Guid accountId)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT plan_id FROM billing.subscriptions WHERE account_id = @a AND workspace_id IS NULL", connection);
        command.Parameters.AddWithValue("a", accountId);
        return (Guid)(await command.ExecuteScalarAsync())!;
    }

    private static string InvoiceEvent(string eventId, string type, DateTimeOffset created, string subscriptionId) =>
        JsonSerializer.Serialize(new
        {
            id = eventId,
            type,
            created = created.ToUnixTimeSeconds(),
            data = new
            {
                @object = new
                {
                    @object = "invoice",
                    id = "in_" + eventId,
                    customer = CustomerId,
                    subscription = subscriptionId,
                },
            },
        });

    private async Task<SubscriptionRow> SubscriptionAsync(Guid accountId)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT status, provider_subscription_id, current_period_start, current_period_end, past_due_since, last_applied_provider_event_id
              FROM billing.subscriptions WHERE account_id = @a AND workspace_id IS NULL
            """,
            connection);
        command.Parameters.AddWithValue("a", accountId);
        await using var reader = await command.ExecuteReaderAsync();
        (await reader.ReadAsync()).Should().BeTrue("the account has its subscription row");
        return new SubscriptionRow(
            reader.GetString(0),
            reader.IsDBNull(1) ? null : reader.GetString(1),
            reader.GetFieldValue<DateTimeOffset>(2),
            reader.GetFieldValue<DateTimeOffset>(3),
            reader.IsDBNull(4) ? null : reader.GetFieldValue<DateTimeOffset>(4),
            reader.IsDBNull(5) ? null : reader.GetString(5));
    }

    private async Task<ReceiptRow> ReceiptAsync(string eventId)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT status, error, park_attempts FROM billing.billing_events WHERE provider_event_id = @id", connection);
        command.Parameters.AddWithValue("id", eventId);
        await using var reader = await command.ExecuteReaderAsync();
        (await reader.ReadAsync()).Should().BeTrue();
        return new ReceiptRow(reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.GetInt32(2));
    }

    private async Task<long> OwnerCountAsync(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private Task<long> SubscriptionAuditRowsAsync(Guid accountId) => OwnerCountAsync(
        "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = 'BillingSubscriptionChanged'",
        ("a", accountId));

    [Fact]
    public async Task AStoredSubscriptionUpdated_LinksTheRow_SetsStatusAndPeriod_MarksTheReceiptProcessed_AndAuditsOnce()
    {
        var clock = new MutableClock(T0);
        using var factory = Host(clock);
        await SeedSubscriptionAsync(_a, T0.AddDays(-30), T0.AddDays(30));
        var periodStart = T0.AddDays(1);
        var periodEnd = T0.AddDays(31);
        await RecordReceiptAsync(
            "evt_proc_update_1", "customer.subscription.updated", BillingEventType.SubscriptionUpdated,
            SubscriptionEvent("evt_proc_update_1", "customer.subscription.updated", T0.AddHours(1), "sub_proc_1", "active", periodStart, periodEnd),
            "sub_proc_1", T0.AddHours(1), T0);

        var summary = await RunPassAsync(factory);

        summary.Applied.Should().Be(1);
        var row = await SubscriptionAsync(_a.AccountId);
        row.ProviderSubscriptionId.Should().Be("sub_proc_1", "the unlinked row is linked to the only candidate");
        row.Status.Should().Be("Active");
        row.PeriodStart.Should().Be(periodStart);
        row.PeriodEnd.Should().Be(periodEnd);
        row.LastAppliedEventId.Should().Be("evt_proc_update_1");
        (await ReceiptAsync("evt_proc_update_1")).Status.Should().Be("Processed");
        (await SubscriptionAuditRowsAsync(_a.AccountId)).Should().Be(1, "the changed terms are audited once on the account");
    }

    [Fact]
    public async Task ASettledCheckout_MovesAFreeRowToTheMappedPaidPlan_OnceAndAuditsIt()
    {
        var clock = new MutableClock(T0.AddHours(2));
        using var factory = Host(clock, "price_pro_test");
        await SeedFreeSubscriptionAsync(_a);
        await RecordReceiptAsync(
            "evt_plan_1", "customer.subscription.updated", BillingEventType.SubscriptionUpdated,
            PricedSubscriptionEvent("evt_plan_1", T0.AddHours(1), "sub_plan_1", "active", "price_pro_test", T0, T0.AddDays(30)),
            "sub_plan_1", T0.AddHours(1), T0);

        (await RunPassAsync(factory)).Applied.Should().Be(1);

        (await PlanIdOfAsync(_a.AccountId)).Should().Be(PlanCatalogSeed.ProId, "the paid subscription is on the plan of its price");
        (await ReadPlanAsync(factory, _a)).CurrentPlan.Code.Should().Be("pro");
        (await SubscriptionAuditRowsAsync(_a.AccountId)).Should().Be(1);

        // The same state again changes nothing: a second delivery of the settled subscription is not a second change.
        await RecordReceiptAsync(
            "evt_plan_2", "customer.subscription.updated", BillingEventType.SubscriptionUpdated,
            PricedSubscriptionEvent("evt_plan_2", T0.AddHours(1.5), "sub_plan_1", "active", "price_pro_test", T0, T0.AddDays(30)),
            "sub_plan_1", T0.AddHours(1.5), T0.AddHours(1));
        (await RunPassAsync(factory)).Applied.Should().Be(1);
        (await SubscriptionAuditRowsAsync(_a.AccountId)).Should().Be(1);
    }

    [Fact]
    public async Task ACheckoutWhoseInvoiceArrivesFirst_StillMovesTheFreeRowToThePaidPlan_AndAnOlderStateDoesNotMoveItBack()
    {
        // What a real checkout sends: the paid invoice and the created subscription of one second, the invoice first, and no update.
        var clock = new MutableClock(T0.AddHours(2));
        using var factory = Host(clock, "price_pro_test");
        await SeedFreeSubscriptionAsync(_a);
        await RecordReceiptAsync(
            "evt_first_paid", "invoice.paid", BillingEventType.InvoicePaid,
            InvoiceEvent("evt_first_paid", "invoice.paid", T0.AddHours(1), "sub_first_1"), "in_evt_first_paid", T0.AddHours(1), T0);
        (await RunPassAsync(factory)).Applied.Should().Be(1);
        (await PlanIdOfAsync(_a.AccountId)).Should().Be(PlanCatalogSeed.FreeId, "an invoice does not name a plan");

        await RecordReceiptAsync(
            "evt_first_created", "customer.subscription.created", BillingEventType.SubscriptionCreated,
            PricedSubscriptionEvent(
                "evt_first_created", T0.AddHours(1), "sub_first_1", "active", "price_pro_test", T0, T0.AddDays(30), "customer.subscription.created"),
            "sub_first_1", T0.AddHours(1), T0.AddMinutes(1));
        (await RunPassAsync(factory)).Applied.Should().Be(1);

        (await PlanIdOfAsync(_a.AccountId)).Should().Be(PlanCatalogSeed.ProId, "the account paid for it");
        var row = await SubscriptionAsync(_a.AccountId);
        row.PeriodEnd.Should().Be(T0.AddDays(30));
        row.LastAppliedEventId.Should().Be("evt_first_paid", "the order of the row never goes back");

        await RecordReceiptAsync(
            "evt_first_old", "customer.subscription.updated", BillingEventType.SubscriptionUpdated,
            PricedSubscriptionEvent("evt_first_old", T0.AddMinutes(30), "sub_first_1", "active", "price_pro_test", T0, T0.AddDays(10)),
            "sub_first_1", T0.AddMinutes(30), T0.AddMinutes(2));
        await RunPassAsync(factory);
        (await ReceiptAsync("evt_first_old")).Status.Should().Be("Superseded");
        (await SubscriptionAsync(_a.AccountId)).PeriodEnd.Should().Be(T0.AddDays(30));
    }

    [Fact]
    public async Task AnOldPaidState_BehindANewerUnpaidOneThatWasDropped_OpensNoPlan()
    {
        // Delivered newest first: the invoice, then the unpaid state, then the paid state that came before both.
        var clock = new MutableClock(T0.AddHours(4));
        using var factory = Host(clock, "price_pro_test");
        await SeedFreeSubscriptionAsync(_a);
        await RecordReceiptAsync(
            "evt_rev_3", "invoice.paid", BillingEventType.InvoicePaid,
            InvoiceEvent("evt_rev_3", "invoice.paid", T0.AddHours(3), "sub_rev_1"), "in_evt_rev_3", T0.AddHours(3), T0);
        await RunPassAsync(factory);
        await RecordReceiptAsync(
            "evt_rev_2", "customer.subscription.updated", BillingEventType.SubscriptionUpdated,
            PricedSubscriptionEvent("evt_rev_2", T0.AddHours(2), "sub_rev_1", "past_due", "price_pro_test", T0, T0.AddDays(30)),
            "sub_rev_1", T0.AddHours(2), T0.AddMinutes(1));
        await RunPassAsync(factory);
        await RecordReceiptAsync(
            "evt_rev_1", "customer.subscription.updated", BillingEventType.SubscriptionUpdated,
            PricedSubscriptionEvent("evt_rev_1", T0.AddHours(1), "sub_rev_1", "active", "price_pro_test", T0, T0.AddDays(30)),
            "sub_rev_1", T0.AddHours(1), T0.AddMinutes(2));
        await RunPassAsync(factory);

        (await ReceiptAsync("evt_rev_2")).Status.Should().Be("Superseded");
        (await ReceiptAsync("evt_rev_1")).Status.Should().Be("Superseded", "a newer state was already read");
        (await PlanIdOfAsync(_a.AccountId)).Should().Be(PlanCatalogSeed.FreeId);
    }

    [Fact]
    public async Task AnIncompleteCheckout_OrAnUnmappedPrice_LeavesTheFreePlan()
    {
        var clock = new MutableClock(T0.AddHours(2));
        using var factory = Host(clock, "price_pro_test");
        await SeedFreeSubscriptionAsync(_a);
        await RecordReceiptAsync(
            "evt_plan_inc", "customer.subscription.updated", BillingEventType.SubscriptionUpdated,
            PricedSubscriptionEvent("evt_plan_inc", T0.AddHours(1), "sub_plan_2", "incomplete", "price_pro_test", T0, T0.AddDays(30)),
            "sub_plan_2", T0.AddHours(1), T0);
        await RunPassAsync(factory);
        (await PlanIdOfAsync(_a.AccountId)).Should().Be(PlanCatalogSeed.FreeId, "an unpaid checkout widens nothing");

        await RecordReceiptAsync(
            "evt_plan_unmapped", "customer.subscription.updated", BillingEventType.SubscriptionUpdated,
            PricedSubscriptionEvent("evt_plan_unmapped", T0.AddHours(1.5), "sub_plan_2", "active", "price_unknown", T0, T0.AddDays(30)),
            "sub_plan_2", T0.AddHours(1.5), T0.AddHours(1));
        await RunPassAsync(factory);
        (await PlanIdOfAsync(_a.AccountId)).Should().Be(PlanCatalogSeed.FreeId, "a price with no mapping never picks a plan");
    }

    [Fact]
    public async Task AnOlderEventAppliedAfterANewerOne_IsSuperseded_AndLeavesTheStateAlone()
    {
        // The clock is past both receipts' arrival times, as it is in production.
        var clock = new MutableClock(T0.AddHours(3));
        using var factory = Host(clock);
        await SeedSubscriptionAsync(_a, T0.AddDays(-30), T0.AddDays(30));
        var newerPeriod = (Start: T0.AddDays(1), End: T0.AddDays(31));
        var olderPeriod = (Start: T0, End: T0.AddDays(30));

        // The newer event is received first, so the pass applies it before the older one.
        await RecordReceiptAsync(
            "evt_ooo_newer", "customer.subscription.updated", BillingEventType.SubscriptionUpdated,
            SubscriptionEvent("evt_ooo_newer", "customer.subscription.updated", T0.AddHours(2), "sub_ooo_1", "active", newerPeriod.Start, newerPeriod.End),
            "sub_ooo_1", T0.AddHours(2), T0.AddMinutes(10));
        await RecordReceiptAsync(
            "evt_ooo_older", "customer.subscription.updated", BillingEventType.SubscriptionUpdated,
            SubscriptionEvent("evt_ooo_older", "customer.subscription.updated", T0.AddHours(1), "sub_ooo_1", "active", olderPeriod.Start, olderPeriod.End),
            "sub_ooo_1", T0.AddHours(1), T0.AddMinutes(20));

        var summary = await RunPassAsync(factory);

        summary.Should().Be(new BillingEventRunSummary(1, 1, 0, 0, 0));
        (await ReceiptAsync("evt_ooo_older")).Status.Should().Be("Superseded");
        (await ReceiptAsync("evt_ooo_newer")).Status.Should().Be("Processed");
        var row = await SubscriptionAsync(_a.AccountId);
        row.PeriodStart.Should().Be(newerPeriod.Start, "the older event does not roll the period back");
        row.PeriodEnd.Should().Be(newerPeriod.End);
        row.LastAppliedEventId.Should().Be("evt_ooo_newer");
        (await SubscriptionAuditRowsAsync(_a.AccountId)).Should().Be(1, "only the applied event changes the account");
    }

    [Fact]
    public async Task AnEventForAnUnknownSubscription_IsParked_RetriedAfterBackoff_AndFailedAtTheCap()
    {
        var clock = new MutableClock(T0);
        using var factory = Host(clock);
        await SeedSubscriptionAsync(_a, T0.AddDays(-30), T0.AddDays(30), "sub_known_1");
        await RecordReceiptAsync(
            "evt_park_1", "customer.subscription.updated", BillingEventType.SubscriptionUpdated,
            SubscriptionEvent("evt_park_1", "customer.subscription.updated", T0.AddHours(1), "sub_unknown_1", "active", T0, T0.AddDays(30)),
            "sub_unknown_1", T0.AddHours(1), T0);

        (await RunPassAsync(factory)).Parked.Should().Be(1);
        var parked = await ReceiptAsync("evt_park_1");
        parked.Status.Should().Be("Parked");
        parked.ParkAttempts.Should().Be(1);

        (await RunPassAsync(factory)).Total.Should().Be(0, "a parked event waits out its back-off before the next try");

        for (var attempt = 2; attempt <= BillingEventRunner.MaxParkAttempts; attempt++)
        {
            clock.UtcNow = clock.UtcNow.AddHours(1);
            (await ReceiptAsync("evt_park_1")).ParkAttempts.Should().Be(attempt - 1, "each pass that parks the event counts once");
            var summary = await RunPassAsync(factory);
            if (attempt < BillingEventRunner.MaxParkAttempts)
                summary.Should().Be(new BillingEventRunSummary(0, 0, 1, 0, 0), $"try {attempt} parks again while the subscription is unknown");
            else
                summary.Should().Be(new BillingEventRunSummary(0, 0, 0, 1, 0), "the cap is reached and the event is failed for good");
        }

        var failed = await ReceiptAsync("evt_park_1");
        failed.Status.Should().Be("Failed");
        failed.Error.Should().Be("Parked too long: the subscription was never found.");
        (await SubscriptionAsync(_a.AccountId)).ProviderSubscriptionId.Should().Be("sub_known_1", "the known subscription is untouched");
    }

    [Fact]
    public async Task TwoProcessorsOnOneReceipt_ApplyItOnce()
    {
        var clock = new MutableClock(T0);
        using var factory = Host(clock);
        await SeedSubscriptionAsync(_a, T0.AddDays(-30), T0.AddDays(30));
        await RecordReceiptAsync(
            "evt_race_pass", "customer.subscription.updated", BillingEventType.SubscriptionUpdated,
            SubscriptionEvent("evt_race_pass", "customer.subscription.updated", T0.AddHours(1), "sub_race_1", "active", T0.AddDays(1), T0.AddDays(31)),
            "sub_race_1", T0.AddHours(1), T0);

        var summaries = await Task.WhenAll(RunPassAsync(factory), RunPassAsync(factory));

        summaries.Sum(s => s.Applied).Should().Be(1, "the receipt is applied by exactly one of the two processors");
        (await ReceiptAsync("evt_race_pass")).Status.Should().Be("Processed");
        (await SubscriptionAuditRowsAsync(_a.AccountId)).Should().Be(1);
    }

    [Fact]
    public async Task FourConcurrentApplyCallsOnOneReceipt_OneAppliesAndTheRestSkip()
    {
        var clock = new MutableClock(T0);
        using var factory = Host(clock);
        await SeedSubscriptionAsync(_a, T0.AddDays(-30), T0.AddDays(30));
        await RecordReceiptAsync(
            "evt_race_store", "customer.subscription.updated", BillingEventType.SubscriptionUpdated,
            SubscriptionEvent("evt_race_store", "customer.subscription.updated", T0.AddHours(1), "sub_race_2", "active", T0.AddDays(1), T0.AddDays(31)),
            "sub_race_2", T0.AddHours(1), T0);
        var id = await IdOfReceiptAsync("evt_race_store");

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            await using var scope = factory.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<IBillingEventStore>().ApplyAsync(id, CancellationToken.None);
        }));

        outcomes.Count(o => o == BillingEventOutcomeKind.Applied).Should().Be(1, "FOR UPDATE SKIP LOCKED lets one caller claim the receipt");
        outcomes.Count(o => o is null).Should().Be(3, "the other callers skip the receipt, they never wait on it");
        (await SubscriptionAuditRowsAsync(_a.AccountId)).Should().Be(1);
    }

    private async Task<Guid> IdOfReceiptAsync(string eventId)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT id FROM billing.billing_events WHERE provider_event_id = @id", connection);
        command.Parameters.AddWithValue("id", eventId);
        return (Guid)(await command.ExecuteScalarAsync())!;
    }

    [Fact]
    public async Task InvoicePaymentFailed_MovesActiveToPastDue_KeepsTheFirstFailureTime_AndInvoicePaidClearsIt()
    {
        var clock = new MutableClock(T0.AddHours(1));
        using var factory = Host(clock);
        await SeedSubscriptionAsync(_a, T0.AddDays(-30), T0.AddDays(60), "sub_pd_1");

        await RecordReceiptAsync(
            "evt_pd_fail_1", "invoice.payment_failed", BillingEventType.InvoicePaymentFailed,
            InvoiceEvent("evt_pd_fail_1", "invoice.payment_failed", T0.AddHours(1), "sub_pd_1"),
            "in_evt_pd_fail_1", T0.AddHours(1), T0.AddHours(1));
        (await RunPassAsync(factory)).Applied.Should().Be(1);

        var pastDue = await SubscriptionAsync(_a.AccountId);
        pastDue.Status.Should().Be("PastDue");
        pastDue.PastDueSince.Should().Be(T0.AddHours(1), "the first failure starts the grace");

        clock.UtcNow = T0.AddDays(2);
        await RecordReceiptAsync(
            "evt_pd_fail_2", "invoice.payment_failed", BillingEventType.InvoicePaymentFailed,
            InvoiceEvent("evt_pd_fail_2", "invoice.payment_failed", T0.AddDays(2), "sub_pd_1"),
            "in_evt_pd_fail_2", T0.AddDays(2), T0.AddDays(2));
        (await RunPassAsync(factory)).Applied.Should().Be(1, "a repeated failure is applied as a confirmation");

        var repeated = await SubscriptionAsync(_a.AccountId);
        repeated.Status.Should().Be("PastDue");
        repeated.PastDueSince.Should().Be(T0.AddHours(1), "a repeated failure does not restart the grace");
        (await ReceiptAsync("evt_pd_fail_2")).Status.Should().Be("Processed");

        // The paid plan holds inside the grace and after it, while its period lasts: an overdue payment stops new members only.
        (await ReadPlanAsync(factory, _a)).CurrentPlan.Code.Should().Be("pro", "inside the grace the paid plan holds");
        clock.UtcNow = T0.AddDays(20);
        var overdue = await ReadPlanAsync(factory, _a);
        overdue.CurrentPlan.Code.Should().Be("pro", "after the grace the account keeps what it has");
        overdue.Subscription!.PaymentFailing.Should().BeTrue();
        clock.UtcNow = T0.AddDays(60);
        (await ReadPlanAsync(factory, _a)).CurrentPlan.Code.Should().Be("free", "the period was never paid for beyond its end");

        clock.UtcNow = T0.AddDays(21);
        await RecordReceiptAsync(
            "evt_pd_paid", "invoice.paid", BillingEventType.InvoicePaid,
            InvoiceEvent("evt_pd_paid", "invoice.paid", T0.AddDays(21), "sub_pd_1"),
            "in_evt_pd_paid", T0.AddDays(21), T0.AddDays(21));
        (await RunPassAsync(factory)).Applied.Should().Be(1);

        var paid = await SubscriptionAsync(_a.AccountId);
        paid.Status.Should().Be("Active");
        paid.PastDueSince.Should().BeNull("a paid invoice clears the failure");
        (await ReadPlanAsync(factory, _a)).CurrentPlan.Code.Should().Be("pro");
    }

    [Fact]
    public async Task SubscriptionDeleted_GivesCanceled_AndTheAccountFallsBackToTheDefaultPlan()
    {
        var clock = new MutableClock(T0.AddHours(1));
        using var factory = Host(clock);
        await SeedSubscriptionAsync(_a, T0.AddDays(-30), T0.AddDays(60), "sub_del_1");
        await RecordReceiptAsync(
            "evt_del_1", "customer.subscription.deleted", BillingEventType.SubscriptionDeleted,
            SubscriptionEvent("evt_del_1", "customer.subscription.deleted", T0.AddHours(1), "sub_del_1", "canceled", T0, T0.AddDays(60)),
            "sub_del_1", T0.AddHours(1), T0.AddHours(1));

        (await RunPassAsync(factory)).Applied.Should().Be(1);

        (await SubscriptionAsync(_a.AccountId)).Status.Should().Be("Canceled");
        (await ReceiptAsync("evt_del_1")).Status.Should().Be("Processed");
        (await SubscriptionAuditRowsAsync(_a.AccountId)).Should().Be(1);
        (await ReadPlanAsync(factory, _a)).CurrentPlan.Code.Should().Be("free");
    }

    [Fact]
    public async Task TheApplicationLogin_CannotUpdateOrDeleteSubscriptionsOrReceipts()
    {
        await SeedSubscriptionAsync(_a, T0.AddDays(-30), T0.AddDays(60), "sub_role_1");
        await RecordReceiptAsync(
            "evt_role_1", "invoice.paid", BillingEventType.InvoicePaid,
            InvoiceEvent("evt_role_1", "invoice.paid", T0, "sub_role_1"), "in_evt_role_1", T0, T0);

        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();

        await AssertPermissionDeniedAsync(connection, "UPDATE billing.subscriptions SET status = 'Canceled'");
        await AssertPermissionDeniedAsync(connection, "DELETE FROM billing.subscriptions");
        await AssertPermissionDeniedAsync(connection, "UPDATE billing.billing_events SET status = 'Processed'");
        await AssertPermissionDeniedAsync(connection, "DELETE FROM billing.billing_events");

        (await SubscriptionAsync(_a.AccountId)).Status.Should().Be("Active", "the refused writes changed nothing");
        (await ReceiptAsync("evt_role_1")).Status.Should().Be("Received");
    }

    private static async Task AssertPermissionDeniedAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        var act = () => command.ExecuteNonQueryAsync();
        var thrown = await act.Should().ThrowAsync<PostgresException>();
        thrown.Which.SqlState.Should().Be("42501", $"the application login has no grant for: {sql}");
    }

    [Fact]
    public async Task ThePlanQuery_ShowsTheSubscriptionBlock_OnlyToTheAccountThatOwnsIt()
    {
        var clock = new MutableClock(T0);
        using var factory = Host(clock);
        await SeedSubscriptionAsync(_a, T0.AddDays(-30), T0.AddDays(60), "sub_scope_1");

        var owner = await ReadPlanAsync(factory, _a);
        owner.CurrentPlan.Code.Should().Be("pro");
        owner.Subscription.Should().NotBeNull("the owning account sees its subscription");
        owner.Subscription!.Status.Should().Be("Active");
        owner.Subscription.PaymentFailing.Should().BeFalse();

        var other = await ReadPlanAsync(factory, _b);
        other.CurrentPlan.Code.Should().Be("free", "another account is on the default plan");
        other.Subscription.Should().BeNull("another account's subscription is not visible in its scope");
    }
}
