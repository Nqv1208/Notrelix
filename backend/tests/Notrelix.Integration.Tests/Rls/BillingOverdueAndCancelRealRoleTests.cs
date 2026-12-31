using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.API;
using Notrelix.Application.Features.Billing.Events;
using Notrelix.Application.Features.Billing.Lifecycle;
using Notrelix.Application.Features.Billing.Operations;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Application.Features.Billing.Subscriptions;
using Notrelix.Application.Features.Billing.Webhooks;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Domain.Billing.Customers;
using Notrelix.Domain.Billing.Plans;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Domain.Governance.Roles;
using Notrelix.Domain.Common;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Billing;
using Notrelix.Infrastructure.Data;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// What happens when a customer stops paying or asks to end, on the real database roles and over HTTP. An overdue payment stops new
/// people only, after its grace; the end of a subscription is asked at the provider (a fake here) and takes effect on the
/// provider's stored events alone, whatever their order.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingOverdueAndCancelRealRoleTests : IAsyncLifetime
{
    private const string Function = "ops.request_billing_subscription_operation(uuid,uuid,uuid,uuid,text,bigint,timestamptz)";
    private const string Customer = "cus_end_a";
    private const string Sub = "sub_end_a";
    private const string Schedule = "sub_sched_end_a";
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset PeriodEnd = T0.AddDays(29);

    private readonly AppRoleTestContainer _fixture;
    private readonly MutableClock _clock = new(T0);
    private readonly FakeSubscriptions _provider = new();
    private WebApplicationFactory<Program> _host = null!;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private int _sequence;

    public BillingOverdueAndCancelRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "billing-end-a@example.com", "EndA", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "billing-end-b@example.com", "EndB", "hash");
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _a);
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _b);
        _host = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString, new Dictionary<string, string?>
        {
            [BillingOperationProcessingOptions.SectionName + ":Enabled"] = "false",
            [BillingEventProcessingOptions.SectionName + ":Enabled"] = "false",
            [BillingLifecycleOptions.SectionName + ":Enabled"] = "false",
            ["Billing:Stripe:Prices:pro"] = "price_pro",
            ["Billing:Stripe:Prices:team"] = "price_team",
        }).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IBillingSubscriptionProvider>();
            services.AddSingleton<IBillingSubscriptionProvider>(_provider);
            services.RemoveAll<IDateTimeProvider>();
            services.AddSingleton<IDateTimeProvider>(_clock);
        }));
    }

    public Task DisposeAsync()
    {
        _host.Dispose();
        return Task.CompletedTask;
    }

    private sealed class MutableClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = now;
    }

    private sealed class FakeSubscriptions : IBillingSubscriptionProvider
    {
        public Task<BillingProviderResult<ProviderSubscriptions>> ListSubscriptionsAsync(string providerCustomerId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public List<SetProviderCancellation> Changes { get; } = [];
        public BillingProviderResult<ProviderSubscriptionTerms>? Result { get; set; }

        public Task<BillingProviderResult<ProviderSubscriptionTerms>> SetCancelAtPeriodEndAsync(SetProviderCancellation request, CancellationToken cancellationToken)
        {
            lock (Changes) Changes.Add(request);
            return Task.FromResult(Result ?? BillingProviderResult<ProviderSubscriptionTerms>.Success(new(request.CancelAtPeriodEnd)));
        }

        public List<(string Id, int Quantity)> Quantities { get; } = [];
        public List<string?> QuantitySchedules { get; } = [];
        public List<SchedulePlanChange> Schedules { get; } = [];
        public List<string> Releases { get; } = [];

        public bool CanSell(string planFamily) => planFamily is "pro" or "team";

        public Task<BillingProviderResult<ProviderScheduledChange>> SchedulePlanChangeAsync(SchedulePlanChange request, CancellationToken cancellationToken)
        {
            lock (Schedules) Schedules.Add(request);
            return Task.FromResult(BillingProviderResult<ProviderScheduledChange>.Success(new(Schedule, PeriodEnd)));
        }

        public Task<BillingProviderResult<ProviderScheduleReleased>> ReleaseScheduleAsync(string providerScheduleId, CancellationToken cancellationToken)
        {
            Releases.Add(providerScheduleId);
            return Task.FromResult(BillingProviderResult<ProviderScheduleReleased>.Success(new(providerScheduleId)));
        }

        public Task<BillingProviderResult<ProviderSubscriptionQuantity>> SetQuantityAsync(
            string providerSubscriptionId, int quantity, CancellationToken cancellationToken, string? providerScheduleId = null)
        {
            QuantitySchedules.Add(providerScheduleId);
            Quantities.Add((providerSubscriptionId, quantity));
            return Task.FromResult(BillingProviderResult<ProviderSubscriptionQuantity>.Success(new(quantity)));
        }
    }

    // ───────────────────────── Seeds, provider events and worker passes ─────────────────────────

    private async Task SeedSubscriptionAsync(
        AppRoleTenant tenant, string? providerId = Sub, SubscriptionTier tier = SubscriptionTier.Pro, bool ending = false)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        var subscription = Subscription.Create(
            tenant.AccountId, tier == SubscriptionTier.Free ? PlanCatalogSeed.FreeId : PlanCatalogSeed.ProId, tier,
            T0.AddDays(-1), PeriodEnd, tenant.User.Id, T0.AddDays(-1));
        if (providerId is not null)
        {
            owner.BillingCustomers.Add(BillingCustomer.Create(tenant.AccountId, Customer, null, T0.AddDays(-31)));
            subscription.LinkProviderSubscription(providerId, null, T0.AddDays(-1));
        }

        if (ending) subscription.ScheduleCancellation(tenant.User.Id, T0.AddHours(-1));
        owner.Subscriptions.Add(subscription);
        await owner.SaveChangesAsync();
    }

    /// <summary>Stores one provider event through the receipt function on the application login, the way the webhook does.</summary>
    private async Task ReceiveAsync(string type, string eventId, DateTimeOffset created, string objectId, object providerObject)
    {
        var json = JsonSerializer.Serialize(new { id = eventId, type, created = created.ToUnixTimeSeconds(), data = new { @object = providerObject } });
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT ops.record_billing_webhook_receipt(@id, @event, @providerType, @type, 'Received', @object, @raw::jsonb, @created, @received)", connection);
        command.Parameters.AddWithValue("id", Guid.NewGuid());
        command.Parameters.AddWithValue("event", eventId);
        command.Parameters.AddWithValue("providerType", type);
        command.Parameters.AddWithValue("type", BillingEventTypeMap.Map(type)!.Value.ToString());
        command.Parameters.AddWithValue("object", objectId);
        command.Parameters.AddWithValue("raw", json);
        command.Parameters.AddWithValue("created", created);
        // Stored a moment before the worker runs, in the order the test sends them.
        command.Parameters.AddWithValue("received", _clock.UtcNow.AddMinutes(-1).AddMilliseconds(_sequence++));
        (await command.ExecuteScalarAsync())!.ToString().Should().Be("Stored");
    }

    private Task SubscriptionEventAsync(
        string eventId, DateTimeOffset created, bool ends, string status = "active", string type = "customer.subscription.updated",
        DateTimeOffset? periodEnd = null, int quantity = 1, string price = "price_pro", string? schedule = null) =>
        ReceiveAsync(type, eventId, created, Sub, new
        {
            @object = "subscription",
            id = Sub,
            customer = Customer,
            status,
            schedule,
            cancel_at_period_end = ends,
            items = new
            {
                data = new[]
                {
                    new
                    {
                        quantity,
                        price = new { id = price },
                        current_period_start = (periodEnd ?? PeriodEnd).AddDays(-30).ToUnixTimeSeconds(),
                        current_period_end = (periodEnd ?? PeriodEnd).ToUnixTimeSeconds(),
                    },
                },
            },
        });

    private Task InvoiceEventAsync(string type, string eventId, string invoiceId, string status, DateTimeOffset created, int attempts = 1) =>
        ReceiveAsync(type, eventId, created, invoiceId, new
        {
            @object = "invoice",
            id = invoiceId,
            number = "NTX-" + invoiceId,
            customer = Customer,
            status,
            currency = "vnd",
            created = T0.ToUnixTimeSeconds(),
            attempt_count = attempts,
            subtotal = 1_068_000,
            total = 1_068_000,
            amount_due = 1_068_000,
            status_transitions = new { finalized_at = T0.ToUnixTimeSeconds(), paid_at = status == "paid" ? created.ToUnixTimeSeconds() : (long?)null },
            parent = new { subscription_details = new { subscription = Sub } },
            lines = new { has_more = false, data = new[] { new { amount = 1_068_000, description = "12 x Pro" } } },
        });

    private async Task<T> WorkerAsync<TRunner, T>(Func<TRunner, Task<T>> run) where TRunner : notnull
    {
        await using var scope = _host.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        return await run(scope.ServiceProvider.GetRequiredService<TRunner>());
    }

    private Task<BillingEventRunSummary> ApplyEventsAsync() =>
        WorkerAsync<BillingEventRunner, BillingEventRunSummary>(r => r.RunOnceAsync(100, CancellationToken.None));

    private Task<BillingOperationRunSummary> RunOperationsAsync() =>
        WorkerAsync<BillingOperationRunner, BillingOperationRunSummary>(r => r.RunOnceAsync(20, CancellationToken.None));

    private Task<BillingLifecycleRunSummary> RunLifecycleAsync() =>
        WorkerAsync<BillingLifecycleRunner, BillingLifecycleRunSummary>(r => r.RunOnceAsync(100, CancellationToken.None));

    private Task<int> BillMembersAsync() =>
        WorkerAsync<BillingSeatQuantityRunner, int>(r => r.RunOnceAsync(100, CancellationToken.None));

    private Task<int> StopClosedAccountsAsync() =>
        WorkerAsync<BillingAccountClosureRunner, int>(r => r.RunOnceAsync(100, CancellationToken.None));

    [Fact]
    public async Task AClosedAccount_HasItsSubscriptionEndedWithThePeriod_AndReopeningDoesNotResumeIt()
    {
        await SeedSubscriptionAsync(_a);
        await SeedSubscriptionAsync(_b, providerId: null);
        (await StopClosedAccountsAsync()).Should().Be(0, "no account is closed");

        await SetAccountsAsync(a => a.Archive(_a.User.Id, DateTimeOffset.UtcNow));
        (await StopClosedAccountsAsync()).Should().Be(1, "the other closed account is not billed by the provider");
        _provider.Changes.Should().ContainSingle(c => c.ProviderSubscriptionId == Sub && c.CancelAtPeriodEnd);

        await SubscriptionEventAsync("evt_closed_1", T0.AddMinutes(1), ends: true);
        await ApplyEventsAsync();
        (await StopClosedAccountsAsync()).Should().Be(0, "the provider reported that it ends");

        await SetAccountsAsync(a => a.Reopen(_a.User.Id, DateTimeOffset.UtcNow));
        (await StopClosedAccountsAsync()).Should().Be(0);
        _provider.Changes.Should().ContainSingle("nothing asks the provider to renew again");
    }

    private async Task SetAccountsAsync(Action<Account> change)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        foreach (var account in await owner.Accounts.IgnoreQueryFilters().ToListAsync()) change(account);
        await owner.SaveChangesAsync();
    }

    [Fact]
    public async Task TheBilledMembers_FollowPeopleWhoJoinAndLeave_AndGuestsAreFree()
    {
        await SeedSubscriptionAsync(_a);
        await SeedSubscriptionAsync(_b, providerId: null);
        await SubscriptionEventAsync("evt_members_1", T0, ends: false);
        await ApplyEventsAsync();
        (await BillMembersAsync()).Should().Be(0, "one member is billed and one is there; the other account is not billed by the provider");

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using (var owner = _fixture.CreateOwnerContext(system))
        {
            var joined = User.Create("billed-member@example.com", "Joined", "hash", T0, hasPasswordCredential: true);
            var guest = User.Create("billed-guest@example.com", "Guest", "hash", T0, hasPasswordCredential: true);
            owner.Users.AddRange(joined, guest);
            owner.WorkspaceMembers.Add(WorkspaceMember.Create(_a.AccountId, _a.WorkspaceId, joined.Id, WorkspaceRole.Member, _a.User.Id, T0));
            owner.WorkspaceMembers.Add(WorkspaceMember.Create(_a.AccountId, _a.WorkspaceId, guest.Id, WorkspaceRole.Guest, _a.User.Id, T0));
            await owner.SaveChangesAsync();
        }

        (await BillMembersAsync()).Should().Be(1);
        _provider.Quantities.Should().Equal((Sub, 2));

        await SubscriptionEventAsync("evt_members_2", T0.AddMinutes(1), ends: false, quantity: 2);
        await ApplyEventsAsync();
        (await BillMembersAsync()).Should().Be(0, "the provider reported the new number");

        await using (var owner = _fixture.CreateOwnerContext(system))
        {
            await owner.WorkspaceMembers.Where(m => m.WorkspaceId == _a.WorkspaceId && m.UserId != _a.User.Id && m.Role == WorkspaceRole.Member)
                .ExecuteDeleteAsync();
        }

        await BillMembersAsync();
        _provider.Quantities.Should().Equal((Sub, 2), (Sub, 1));
    }

    // ───────────────────────── Requests and reads ─────────────────────────

    private async Task<(HttpStatusCode Status, JsonElement Body, string Text)> SendAsync(User who, HttpMethod method, string url, object? body = null)
    {
        string token;
        using (var scope = _host.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = _host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text).RootElement, text);
    }

    private static string Billing(AppRoleTenant tenant) => $"/api/v1/workspaces/{tenant.WorkspaceId}/billing";

    private async Task<JsonElement> ReadAsync(User? who = null)
    {
        var read = await SendAsync(who ?? _a.User, HttpMethod.Get, Billing(_a) + "/subscription");
        read.Status.Should().Be(HttpStatusCode.OK, read.Text);
        return read.Body;
    }

    private async Task<(HttpStatusCode Status, JsonElement Body, string Text)> ChangeAsync(
        string change, Guid operation, long? version = null, User? who = null, AppRoleTenant? tenant = null) =>
        await SendAsync(who ?? _a.User, HttpMethod.Post, $"{Billing(tenant ?? _a)}/subscription/{change}",
            new { operationId = operation, expectedVersion = version ?? await VersionAsync() });

    private async Task<T> OwnerScalarAsync<T>(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private Task<T> SubscriptionAsync<T>(string column) => OwnerScalarAsync<T>(
        $"SELECT {column} FROM billing.subscriptions WHERE account_id = @a AND provider_subscription_id = @s", ("a", _a.AccountId), ("s", Sub));

    private Task<long> VersionAsync() => OwnerScalarAsync<long>(
        "SELECT COALESCE((SELECT version FROM billing.subscriptions WHERE account_id = @a LIMIT 1), 0)", ("a", _a.AccountId));

    private Task<long> AuditCountAsync(string kind) => OwnerScalarAsync<long>(
        "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = @k", ("a", _a.AccountId), ("k", kind));

    private Task<long> OperationCountAsync() => OwnerScalarAsync<long>("SELECT count(*) FROM billing.billing_operations");

    private Task<string> ReceiptStatusAsync(string eventId) =>
        OwnerScalarAsync<string>("SELECT status FROM billing.billing_events WHERE provider_event_id = @e", ("e", eventId));

    /// <summary>Everything the account made and everybody in it, as one value: billing must never change it.</summary>
    private Task<string> CustomerDataAsync() => OwnerScalarAsync<string>("""
        SELECT md5(concat(
            (SELECT string_agg(w::text, '' ORDER BY w.id) FROM workspace.workspaces w),
            (SELECT string_agg(m::text, '' ORDER BY m.id) FROM workspace.workspace_members m),
            (SELECT string_agg(b::text, '' ORDER BY b.id) FROM work.boards b),
            (SELECT string_agg(p::text, '' ORDER BY p.id) FROM docs.pages p)))
        """);

    // ───────────────────────── A lower plan at the period end ─────────────────────────

    private async Task SeedTeamPlanAsync()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        var team = Plan.Create("team", 1, "Team", SubscriptionTier.Pro, Money.Create(49_000, "VND"), BillingPeriod.Monthly, T0.AddDays(-60));
        team.AddLimit(FeatureCode.Create(BillingCapabilityCode.AutomationRule), 20, T0.AddDays(-60));
        ((IHasDomainEvents)team).ClearDomainEvents();
        owner.Plans.Add(team);
        await owner.SaveChangesAsync();
    }

    private async Task<(HttpStatusCode Status, JsonElement Body, string Text)> DowngradeAsync(
        Guid operation, string plan = "team", User? who = null) =>
        await SendAsync(who ?? _a.User, HttpMethod.Post, $"{Billing(_a)}/subscription/downgrade",
            new { operationId = operation, expectedVersion = await VersionAsync(), planCode = plan });

    private async Task ScheduleAsync()
    {
        await SeedSubscriptionAsync(_a);
        await SeedTeamPlanAsync();
        (await DowngradeAsync(Guid.NewGuid())).Status.Should().Be(HttpStatusCode.OK);
        (await RunOperationsAsync()).Succeeded.Should().Be(1);
    }

    private async Task<string?> ScheduledPlanAsync() => await OwnerScalarAsync<string>(
        "SELECT COALESCE((SELECT p.family_key FROM billing.subscriptions s JOIN billing.plans p ON p.id = s.scheduled_plan_id WHERE s.account_id = @a AND s.provider_subscription_id = @s), '')",
        ("a", _a.AccountId), ("s", Sub)) is { Length: > 0 } family ? family : null;

    [Fact]
    public async Task ALowerPlan_ShowsOnlyOnceTheProviderConfirmed_AndTakesEffectOnceAtTheBoundary()
    {
        await SeedSubscriptionAsync(_a);
        await SeedSubscriptionAsync(_b, providerId: null);
        (await ReadAsync()).GetProperty("downgrade").GetProperty("options").GetArrayLength()
            .Should().Be(0, "the catalog holds no lower paid plan yet");
        await SeedTeamPlanAsync();
        var offered = (await ReadAsync()).GetProperty("downgrade").GetProperty("options").EnumerateArray().Single();
        offered.GetProperty("planCode").GetString().Should().Be("team");
        var preview = await SendAsync(_a.User, HttpMethod.Get, $"{Billing(_a)}/subscription/end-preview?planCode=team");
        preview.Body.GetProperty("planName").GetString().Should().Be("Team", preview.Text);
        (await DowngradeAsync(Guid.NewGuid(), "enterprise")).Text.Should().Contain("billing.subscription.not-a-lower-plan");
        (await DowngradeAsync(Guid.NewGuid(), "free")).Text.Should().Contain("billing.subscription.not-a-lower-plan");

        var operation = Guid.NewGuid();
        (await DowngradeAsync(operation)).Status.Should().Be(HttpStatusCode.OK);
        (await ScheduledPlanAsync()).Should().BeNull("the provider has not answered yet");
        (await ReadAsync()).GetProperty("downgrade").GetProperty("pendingChange").GetString().Should().Be("Schedule");
        (await RunOperationsAsync()).Succeeded.Should().Be(1);

        var shown = (await ReadAsync()).GetProperty("downgrade");
        shown.GetProperty("scheduled").GetProperty("planCode").GetString().Should().Be("team");
        shown.GetProperty("scheduled").GetProperty("at").GetDateTimeOffset().Should().Be(PeriodEnd);
        shown.GetProperty("canCancel").GetBoolean().Should().BeTrue();
        shown.GetProperty("options").GetArrayLength().Should().Be(0, "it is already the choice");

        // A report that still names the old price keeps the schedule.
        await SubscriptionEventAsync("evt_down_1", T0.AddMinutes(1), ends: false, schedule: Schedule);
        await ApplyEventsAsync();
        (await ScheduledPlanAsync()).Should().Be("team");
        (await ReadAsync()).GetProperty("planCode").GetString().Should().Be("pro");

        _clock.UtcNow = PeriodEnd.AddMinutes(1);
        await SubscriptionEventAsync(
            "evt_down_2", PeriodEnd, ends: false, price: "price_team", schedule: Schedule, periodEnd: PeriodEnd.AddDays(30));
        (await Task.WhenAll(ApplyEventsAsync(), ApplyEventsAsync())).Sum(p => p.Applied).Should().Be(1);

        var after = await ReadAsync();
        after.GetProperty("planCode").GetString().Should().Be("team");
        after.GetProperty("downgrade").GetProperty("scheduled").ValueKind.Should().Be(JsonValueKind.Null);
        (await OwnerScalarAsync<string>(
            "SELECT actor_source || ':' || summary FROM account.account_admin_changes WHERE account_id = @a AND summary LIKE 'A provider update moved%'",
            ("a", _a.AccountId))).Should().Be("PaymentProvider:A provider update moved the subscription from the Pro plan to the Team plan.");
        (await OwnerScalarAsync<long>(
            "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND summary = 'The scheduled move to a lower plan took effect.'",
            ("a", _a.AccountId))).Should().Be(1);
        (await AuditCountAsync("BillingDowngradeRequested")).Should().Be(1);
        (await OwnerScalarAsync<long>(
            "SELECT count(*) FROM billing.subscriptions WHERE account_id = @b AND scheduled_plan_id IS NOT NULL", ("b", _b.AccountId)))
            .Should().Be(0);
    }

    [Fact]
    public async Task AScheduledLowerPlan_IsCancelledThroughTheProvider_AndOnlyByWhoManagesBilling()
    {
        await ScheduleAsync();
        var admin = await AppRoleMembers.AddAsync(_fixture, _a, "Adm", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");
        foreach (var who in new[] { admin, _b.User })
        {
            (await DowngradeAsync(Guid.NewGuid(), who: who)).Status.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
            (await ChangeAsync("downgrade/cancel", Guid.NewGuid(), who: who)).Status
                .Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        }

        (await ChangeAsync("downgrade/cancel", Guid.NewGuid())).Status.Should().Be(HttpStatusCode.OK);
        (await ScheduledPlanAsync()).Should().Be("team", "the provider has not answered yet");
        await RunOperationsAsync();

        _provider.Releases.Should().Equal(Schedule);
        (await ScheduledPlanAsync()).Should().BeNull();
        (await ChangeAsync("downgrade/cancel", Guid.NewGuid())).Body.GetProperty("alreadyInPlace").GetBoolean().Should().BeTrue();
        (await AuditCountAsync("BillingDowngradeCancelRequested")).Should().Be(1);
    }

    [Fact]
    public async Task AnEndOfTheSubscription_AndAMemberChange_WhileALowerPlanIsScheduled_GoThroughItsSchedule()
    {
        await ScheduleAsync();
        await SubscriptionEventAsync("evt_q_1", T0.AddMinutes(1), ends: false, schedule: Schedule, quantity: 3);
        await ApplyEventsAsync();
        await BillMembersAsync();
        _provider.QuantitySchedules.Should().Equal(Schedule);

        (await ChangeAsync("cancel", Guid.NewGuid())).Status.Should().Be(HttpStatusCode.OK);
        await RunOperationsAsync();
        _provider.Changes[^1].ProviderScheduleId.Should().Be(Schedule);
        (await ScheduledPlanAsync()).Should().BeNull("the provider released the schedule to take the end");

        await SubscriptionEventAsync("evt_q_2", T0.AddMinutes(2), ends: true);
        await ApplyEventsAsync();
        (await DowngradeAsync(Guid.NewGuid())).Text.Should().Contain("billing.subscription.ending");
    }

    [Fact]
    public async Task ACancel_WhileAMoveToALowerPlanHasNoKnownResult_WaitsForIt()
    {
        await SeedSubscriptionAsync(_a);
        await SeedTeamPlanAsync();
        (await DowngradeAsync(Guid.NewGuid())).Status.Should().Be(HttpStatusCode.OK);

        var refused = await ChangeAsync("cancel", Guid.NewGuid());

        refused.Status.Should().Be(HttpStatusCode.Conflict);
        refused.Text.Should().Contain("billing.subscription.change-pending");
        (await ReadAsync()).GetProperty("cancellation").GetProperty("canCancel").GetBoolean().Should().BeFalse();
        (await OperationCountAsync()).Should().Be(1);

        await RunOperationsAsync();
        (await ChangeAsync("cancel", Guid.NewGuid())).Status.Should().Be(HttpStatusCode.OK, "the schedule is recorded and goes with it");
        await RunOperationsAsync();
        _provider.Changes[^1].ProviderScheduleId.Should().Be(Schedule);
    }

    [Fact]
    public async Task AFailedPayment_KeepsTheScheduledPlan_AndAScheduleGoneAtTheProvider_IsForgotten()
    {
        await ScheduleAsync();
        await SubscriptionEventAsync("evt_f_1", T0.AddMinutes(1), ends: false, status: "past_due", schedule: Schedule);
        await ApplyEventsAsync();
        (await ScheduledPlanAsync()).Should().Be("team");
        var overdue = (await ReadAsync()).GetProperty("downgrade");
        overdue.GetProperty("canCancel").GetBoolean().Should().BeTrue();
        (await DowngradeAsync(Guid.NewGuid(), "pro")).Text.Should().Contain("billing.subscription.not-managed");

        await SubscriptionEventAsync("evt_f_2", T0.AddMinutes(2), ends: false, status: "past_due");
        await ApplyEventsAsync();
        (await ScheduledPlanAsync()).Should().BeNull();
    }

    // ───────────────────────── Ending and keeping the subscription ─────────────────────────

    [Fact]
    public async Task AnEndIsAskedAtTheProvider_ShowsWhenReported_IsTakenBack_AndLastlyApplied_WithoutTouchingData()
    {
        await SeedSubscriptionAsync(_a);
        var data = await CustomerDataAsync();
        var cancel = Guid.NewGuid();

        var asked = await ChangeAsync("cancel", cancel);
        asked.Status.Should().Be(HttpStatusCode.OK, asked.Text);
        asked.Body.GetProperty("alreadyInPlace").GetBoolean().Should().BeFalse();
        asked.Body.GetProperty("operation").GetProperty("status").GetString().Should().Be("Pending");
        (await RunOperationsAsync()).Succeeded.Should().Be(1);
        _provider.Changes.Should().Equal(new SetProviderCancellation($"notrelix-billing-operation-{cancel:D}", Sub, true));

        // The provider took it, and nothing here says so until its event arrives.
        (await SubscriptionAsync<bool>("cancel_at_period_end")).Should().BeFalse();
        var waiting = (await ReadAsync()).GetProperty("cancellation");
        waiting.GetProperty("pendingChange").GetString().Should().Be("Cancel");
        waiting.GetProperty("canCancel").GetBoolean().Should().BeFalse();

        await SubscriptionEventAsync("evt_sched", T0.AddMinutes(1), ends: true);
        await ApplyEventsAsync();
        var ending = await ReadAsync();
        ending.GetProperty("cancelAtPeriodEnd").GetBoolean().Should().BeTrue();
        ending.GetProperty("planCode").GetString().Should().Be("pro", "the plan is paid until the period ends");
        ending.GetProperty("nextChange").GetProperty("kind").GetString().Should().Be("Cancels");
        ending.GetProperty("nextChange").GetProperty("at").GetDateTimeOffset().Should().Be(PeriodEnd);
        ending.GetProperty("cancellation").GetProperty("canResume").GetBoolean().Should().BeTrue();
        ending.GetProperty("cancellation").GetProperty("pendingChange").ValueKind.Should().Be(JsonValueKind.Null);

        _clock.UtcNow = T0.AddDays(2);
        var resume = Guid.NewGuid();
        (await ChangeAsync("resume", resume)).Status.Should().Be(HttpStatusCode.OK);
        await RunOperationsAsync();
        _provider.Changes[^1].Should().Be(new SetProviderCancellation($"notrelix-billing-operation-{resume:D}", Sub, false));
        await SubscriptionEventAsync("evt_kept", T0.AddDays(2), ends: false);
        await ApplyEventsAsync();
        (await ReadAsync()).GetProperty("cancelAtPeriodEnd").GetBoolean().Should().BeFalse();

        _clock.UtcNow = T0.AddDays(3);
        (await ChangeAsync("cancel", Guid.NewGuid())).Status.Should().Be(HttpStatusCode.OK, "a person may change their mind again");
        await RunOperationsAsync();
        await SubscriptionEventAsync("evt_sched_2", T0.AddDays(3), ends: true);
        await ApplyEventsAsync();
        (await AuditCountAsync("BillingCancellationRequested")).Should().Be(2);
        (await AuditCountAsync("BillingResumeRequested")).Should().Be(1);

        _clock.UtcNow = PeriodEnd.AddMinutes(1);
        await SubscriptionEventAsync("evt_end", PeriodEnd, ends: true, status: "canceled", type: "customer.subscription.deleted");
        var passes = await Task.WhenAll(ApplyEventsAsync(), ApplyEventsAsync());
        passes.Sum(p => p.Applied).Should().Be(1, "two workers apply one end once");
        (await SubscriptionAsync<string>("status")).Should().Be("Canceled");
        (await Task.WhenAll(RunLifecycleAsync(), RunLifecycleAsync())).Sum(l => l.Created).Should().BeGreaterThanOrEqualTo(1);
        (await OwnerScalarAsync<long>(
            "SELECT count(*) FROM billing.subscriptions WHERE account_id = @a AND status = 'Active' AND tier = 'Free'", ("a", _a.AccountId)))
            .Should().Be(1);

        var after = await ReadAsync();
        after.GetProperty("planCode").GetString().Should().Be("free");
        (await CustomerDataAsync()).Should().Be(data);
        (await SendAsync(_a.User, HttpMethod.Get, $"/api/v1/boards/{_a.BoardId}")).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ADoubleClickOnTwoWorkers_AsksTheProviderOnce()
    {
        await SeedSubscriptionAsync(_a);
        var version = await VersionAsync();

        var clicks = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ChangeAsync("cancel", Guid.NewGuid(), version)));

        clicks.Should().OnlyContain(c => c.Status == HttpStatusCode.OK);
        clicks.Select(c => c.Body.GetProperty("operation").GetProperty("id").GetGuid()).Distinct().Should().ContainSingle();
        await Task.WhenAll(RunOperationsAsync(), RunOperationsAsync(), RunOperationsAsync());
        _provider.Changes.Should().ContainSingle();
        (await OperationCountAsync()).Should().Be(1);
        (await AuditCountAsync("BillingCancellationRequested")).Should().Be(1);
    }

    [Fact]
    public async Task ARepeat_AnOpposite_AStalePage_AndANoOp_EachGetTheirOwnAnswer_AndStoreNothing()
    {
        await SeedSubscriptionAsync(_a);
        var version = await VersionAsync();
        var first = Guid.NewGuid();

        var stale = await ChangeAsync("cancel", Guid.NewGuid(), version - 1);
        stale.Status.Should().Be(HttpStatusCode.Conflict);
        stale.Text.Should().Contain("billing.subscription.stale");
        var nothing = await ChangeAsync("resume", Guid.NewGuid(), version);
        nothing.Body.GetProperty("alreadyInPlace").GetBoolean().Should().BeTrue("the subscription is already kept");
        nothing.Body.GetProperty("operation").ValueKind.Should().Be(JsonValueKind.Null);
        (await OperationCountAsync()).Should().Be(0);

        await ChangeAsync("cancel", first, version);
        (await ChangeAsync("cancel", first, version - 1)).Body.GetProperty("operation").GetProperty("id").GetGuid().Should().Be(first, "a retried request is the same request");
        (await ChangeAsync("resume", first, version)).Text.Should().Contain("billing.operation.id-conflict");
        await RunOperationsAsync();
        (await ChangeAsync("resume", Guid.NewGuid(), version)).Text.Should().Contain("billing.subscription.change-pending");

        // A worker that never hears back does not block the person for ever.
        _clock.UtcNow = T0.AddMinutes(61);
        (await ReadAsync()).GetProperty("cancellation").GetProperty("canCancel").GetBoolean().Should().BeTrue();
        (await ChangeAsync("cancel", Guid.NewGuid(), version)).Body.GetProperty("operation").GetProperty("id").GetGuid().Should().NotBe(first);
        (await OperationCountAsync()).Should().Be(2);
        (await AuditCountAsync("BillingCancellationRequested")).Should().Be(2);
    }

    [Fact]
    public async Task ARequestTheProviderRefused_ChangesNothing_AndMayBeAskedAgain()
    {
        await SeedSubscriptionAsync(_a);
        _provider.Result = BillingProviderResult<ProviderSubscriptionTerms>.Failure(BillingProviderErrors.Rejected, retryable: false);
        var operation = Guid.NewGuid();
        await ChangeAsync("cancel", operation);
        await RunOperationsAsync();

        var read = await SendAsync(_a.User, HttpMethod.Get, $"{Billing(_a)}/operations/{operation}");
        read.Body.GetProperty("status").GetString().Should().Be("Failed");
        read.Body.GetProperty("errorCode").GetString().Should().Be(BillingProviderErrors.Rejected);
        (await SubscriptionAsync<bool>("cancel_at_period_end")).Should().BeFalse();
        (await ReadAsync()).GetProperty("cancellation").GetProperty("canCancel").GetBoolean().Should().BeTrue();
    }

    [Theory]
    [InlineData(SubscriptionTier.Free)]
    [InlineData(SubscriptionTier.Pro)]
    public async Task ASubscriptionTheProviderDoesNotBill_CannotBeEndedByItsOwner(SubscriptionTier tier)
    {
        await SeedSubscriptionAsync(_a, providerId: null, tier);

        var refused = await ChangeAsync("cancel", Guid.NewGuid());

        refused.Status.Should().Be(HttpStatusCode.Conflict);
        refused.Text.Should().Contain("billing.subscription.not-managed");
        (await ReadAsync()).GetProperty("cancellation").GetProperty("canCancel").GetBoolean().Should().BeFalse();
        (await OperationCountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task WhoMayNotManageBilling_AndAnotherAccount_ChangeNothing()
    {
        await SeedSubscriptionAsync(_a);
        var admin = await AppRoleMembers.AddAsync(_fixture, _a, "Adm", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");
        var viewer = await AppRoleMembers.AddAsync(_fixture, _a, "Viewer", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using (var owner = _fixture.CreateOwnerContext(system))
        {
            var role = CustomRole.Create(_a.AccountId, "Bills", null, CustomRoleBase.Member, ["ViewBilling"], [], _a.User.Id, DateTimeOffset.UtcNow);
            owner.CustomRoles.Add(role);
            owner.MemberRoleAssignments.Add(MemberRoleAssignment.Create(_a.AccountId, _a.WorkspaceId, viewer.Id, role.Id, DateTimeOffset.UtcNow));
            await owner.SaveChangesAsync();
        }

        foreach (var change in new[] { "cancel", "resume" })
        {
            foreach (var who in new[] { admin, viewer })
                (await ChangeAsync(change, Guid.NewGuid(), who: who)).Status.Should().Be(HttpStatusCode.Forbidden);
            var stranger = await ChangeAsync(change, Guid.NewGuid(), who: _b.User);
            var unknown = await SendAsync(_b.User, HttpMethod.Post, $"/api/v1/workspaces/{Guid.NewGuid()}/billing/subscription/{change}",
                new { operationId = Guid.NewGuid(), expectedVersion = 1 });
            stranger.Status.Should().Be(unknown.Status, "a workspace of another account looks like one that does not exist");
            stranger.Status.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Forbidden);
        }

        var seen = (await ReadAsync(viewer)).GetProperty("cancellation");
        (seen.GetProperty("canManage").GetBoolean(), seen.GetProperty("canCancel").GetBoolean()).Should().Be((false, false));
        (await OperationCountAsync()).Should().Be(0);
        (await SubscriptionAsync<bool>("cancel_at_period_end")).Should().BeFalse();
    }

    [Fact]
    public async Task ADelegateWithABillingRole_ManagesIt_AndIsListedBesideTheOwner()
    {
        await SeedSubscriptionAsync(_a);
        var delegated = await AppRoleMembers.AddAsync(_fixture, _a, "Delegate", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        var viewer = await AppRoleMembers.AddAsync(_fixture, _a, "Reader", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using (var owner = _fixture.CreateOwnerContext(system))
        {
            var manage = CustomRole.Create(_a.AccountId, "Pays", null, CustomRoleBase.Member, ["ViewBilling", "ManageBilling"], [], _a.User.Id, DateTimeOffset.UtcNow);
            var view = CustomRole.Create(_a.AccountId, "Sees", null, CustomRoleBase.Member, ["ViewBilling"], [], _a.User.Id, DateTimeOffset.UtcNow);
            owner.CustomRoles.AddRange(manage, view);
            owner.MemberRoleAssignments.Add(MemberRoleAssignment.Create(_a.AccountId, _a.WorkspaceId, delegated.Id, manage.Id, DateTimeOffset.UtcNow));
            owner.MemberRoleAssignments.Add(MemberRoleAssignment.Create(_a.AccountId, _a.WorkspaceId, viewer.Id, view.Id, DateTimeOffset.UtcNow));
            await owner.SaveChangesAsync();
        }

        var managers = (await ReadAsync(viewer)).GetProperty("managers").EnumerateArray()
            .Select(m => (m.GetProperty("userId").GetGuid(), m.GetProperty("isOwner").GetBoolean()));
        managers.Should().Equal((_a.User.Id, true), (delegated.Id, false));

        (await ChangeAsync("cancel", Guid.NewGuid(), who: delegated)).Status.Should().Be(HttpStatusCode.OK);
        (await OperationCountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task OnlyTheApplicationLoginExecutesTheFunction_AndOnlyInItsOwnScope()
    {
        await SeedSubscriptionAsync(_a);
        (await OwnerScalarAsync<bool>("SELECT has_function_privilege('notrelix_app', @f, 'EXECUTE')", ("f", Function))).Should().BeTrue();
        foreach (var login in new[] { "notrelix_worker", "notrelix_auth" })
            (await OwnerScalarAsync<bool>("SELECT has_function_privilege(@r, @f, 'EXECUTE')", ("r", login), ("f", Function))).Should().BeFalse();
        (await OwnerScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM pg_proc p, unnest(p.proacl) a WHERE p.oid = CAST(@f AS regprocedure) AND a::text LIKE '=%')", ("f", Function)))
            .Should().BeFalse("the function is not executable by PUBLIC");

        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var scope = new NpgsqlCommand("""
            SELECT set_config('app.request_scope', 'app', true), set_config('app.current_account_id', @a::text, true),
                   set_config('app.current_user_id', @u::text, true), set_config('app.current_workspace_id', @w::text, true)
            """, connection, transaction))
        {
            scope.Parameters.AddWithValue("a", _b.AccountId);
            scope.Parameters.AddWithValue("u", _b.User.Id);
            scope.Parameters.AddWithValue("w", _b.WorkspaceId);
            await scope.ExecuteNonQueryAsync();
        }

        await using var call = new NpgsqlCommand(
            "SELECT outcome FROM ops.request_billing_subscription_operation(@a, @w, @u, @o, 'SubscriptionCancel', 1, @t)", connection, transaction);
        call.Parameters.AddWithValue("a", _a.AccountId);
        call.Parameters.AddWithValue("w", _a.WorkspaceId);
        call.Parameters.AddWithValue("u", _b.User.Id);
        call.Parameters.AddWithValue("o", Guid.NewGuid());
        call.Parameters.AddWithValue("t", T0);
        var act = () => call.ExecuteScalarAsync();
        (await act.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("42501");
        (await OperationCountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task AnEndSchedule_ReportedLate_NeverRevivesAnEndedSubscription_AndALateEndStillEnds()
    {
        await SeedSubscriptionAsync(_a);
        _clock.UtcNow = T0.AddDays(1);

        // The end is received after a later-dated update was applied: what ended stays ended.
        await SubscriptionEventAsync("evt_9_later", T0.AddMinutes(30), ends: true);
        await SubscriptionEventAsync("evt_1_deleted", T0.AddMinutes(20), ends: true, status: "canceled", type: "customer.subscription.deleted");
        await SubscriptionEventAsync("evt_5_between", T0.AddMinutes(25), ends: false);
        await SubscriptionEventAsync("evt_8_after", T0.AddMinutes(40), ends: false);
        await ApplyEventsAsync();

        (await SubscriptionAsync<string>("status")).Should().Be("Canceled");
        (await ReceiptStatusAsync("evt_1_deleted")).Should().Be("Processed");
        (await ReceiptStatusAsync("evt_5_between")).Should().Be("Superseded");
        (await ReceiptStatusAsync("evt_8_after")).Should().Be("Failed", "nothing brings an ended subscription back");
        (await ReadAsync()).GetProperty("cancellation").GetProperty("canResume").GetBoolean().Should().BeFalse();
        (await ChangeAsync("resume", Guid.NewGuid())).Text.Should().Contain("billing.subscription.not-managed");
    }

    [Fact]
    public async Task ARenewalReportedInOneSecond_MovesThePeriod_WhateverTheOrderOfItsEvents()
    {
        await SeedSubscriptionAsync(_a);
        _clock.UtcNow = PeriodEnd.AddMinutes(5);
        await InvoiceEventAsync("invoice.paid", "evt_z", "in_renew", "paid", PeriodEnd);
        await SubscriptionEventAsync("evt_a", PeriodEnd, ends: false, periodEnd: PeriodEnd.AddDays(30));

        await ApplyEventsAsync();

        (await SubscriptionAsync<DateTime>("current_period_end")).Should().Be(PeriodEnd.AddDays(30).UtcDateTime);
        (await ReadAsync()).GetProperty("planCode").GetString().Should().Be("pro", "the customer paid for the new period");
    }

    [Fact]
    public async Task AScheduledEndNoProviderKnows_IsAppliedOnceByTheLifecycleWorker_AndTheAccountIsOnFree()
    {
        await SeedSubscriptionAsync(_a, providerId: null, ending: true);
        (await RunLifecycleAsync()).Canceled.Should().Be(0, "its period is not over");
        var changes = await AuditCountAsync("BillingSubscriptionChanged");
        _clock.UtcNow = PeriodEnd;

        var passes = await Task.WhenAll(RunLifecycleAsync(), RunLifecycleAsync(), RunLifecycleAsync());

        passes.Sum(p => p.Canceled).Should().Be(1);
        (await AuditCountAsync("BillingSubscriptionChanged")).Should().Be(changes + 1);
        await RunLifecycleAsync();
        (await OwnerScalarAsync<string>(
            "SELECT string_agg(tier || ':' || status, ',' ORDER BY created_at) FROM billing.subscriptions WHERE account_id = @a", ("a", _a.AccountId)))
            .Should().Be("Pro:Canceled,Free:Active");
    }

    // ───────────────────────── An overdue payment ─────────────────────────

    private Task<(HttpStatusCode Status, JsonElement Body, string Text)> AcceptInvitationAsync(User invitee) =>
        SendAsync(invitee, HttpMethod.Post, "/api/v1/invitations/accept", new { token = _a.InvitationToken });

    private async Task<(HttpStatusCode Status, JsonElement Body, string Text)> ActivateAsync(User member) =>
        await SendAsync(_a.User, HttpMethod.Post, $"/api/v1/workspaces/{_a.WorkspaceId}/members/{member.Id}/activate", new
        {
            expectedVersion = await OwnerScalarAsync<long>("SELECT version FROM workspace.workspace_members WHERE user_id = @u", ("u", member.Id)),
        });

    [Fact]
    public async Task AnOverduePayment_AfterItsGrace_StopsNewPeopleOnly_AndThePaymentLiftsIt()
    {
        await SeedSubscriptionAsync(_a);
        var invitee = await AppRoleUsers.AddAsync(_fixture, _a.InvitationEmail, "Invitee", "hash");
        var early = await AppRoleMembers.AddAsync(_fixture, _a, "Early", WorkspaceRole.Member, WorkspaceMemberStatus.Suspended, "hash");
        var late = await AppRoleMembers.AddAsync(_fixture, _a, "Late", WorkspaceRole.Guest, WorkspaceMemberStatus.Suspended, "hash");
        _clock.UtcNow = T0.AddMinutes(1);
        await InvoiceEventAsync("invoice.payment_failed", "evt_fail", "in_due", "open", T0);
        await ApplyEventsAsync();

        // Inside the grace: a warning with the last day, and nothing is refused.
        var overdue = (await ReadAsync()).GetProperty("overdue");
        var stops = new DateTimeOffset(2027, 1, 4, 0, 0, 0, TimeSpan.Zero);
        overdue.GetProperty("since").GetDateTimeOffset().Should().Be(T0);
        overdue.GetProperty("restrictedFrom").GetDateTimeOffset().Should().Be(stops);
        overdue.GetProperty("newMembersRefused").GetBoolean().Should().BeFalse();
        overdue.GetProperty("invoice").GetProperty("number").GetString().Should().Be("NTX-in_due");
        overdue.GetProperty("invoice").GetProperty("canPay").GetBoolean().Should().BeTrue();
        _clock.UtcNow = stops.AddSeconds(-1);
        var allowed = await ActivateAsync(early);
        allowed.Status.Should().Be(HttpStatusCode.NoContent, allowed.Text);

        // Past it: nobody new, whichever door they use. The invitation is made to outlive the grace, which its own seven days do not.
        await OwnerScalarAsync<Guid>(
            "UPDATE workspace.workspace_invitations SET expires_at = @e WHERE token_hash = @h RETURNING id",
            ("e", stops.AddDays(7)), ("h", _a.InvitationTokenHash));
        _clock.UtcNow = stops;
        (await ReadAsync()).GetProperty("overdue").GetProperty("newMembersRefused").GetBoolean().Should().BeTrue();
        var refused = await ActivateAsync(late);
        refused.Status.Should().Be(HttpStatusCode.BadRequest, refused.Text);
        refused.Text.Should().Contain("Workspaces_Member_SeatsOnHold");
        var turned = await AcceptInvitationAsync(invitee);
        ((int)turned.Status).Should().BeInRange(400, 499, turned.Text);
        turned.Text.Should().Contain("not taking new people right now").And.NotContain("overdue").And.NotContain("payment");
        (await OwnerScalarAsync<string>("SELECT status FROM workspace.workspace_invitations WHERE token_hash = @h", ("h", _a.InvitationTokenHash)))
            .Should().Be("Pending");

        // Everybody who is already in reads and edits as before, on the paid plan.
        (await ReadAsync()).GetProperty("planCode").GetString().Should().Be("pro");
        (await SendAsync(early, HttpMethod.Get, $"/api/v1/boards/{_a.BoardId}")).Status.Should().Be(HttpStatusCode.OK);
        var edited = await SendAsync(_a.User, HttpMethod.Patch, $"/api/v1/boards/{_a.BoardId}", new
        {
            title = "Still editable",
            expectedVersion = await OwnerScalarAsync<long>("SELECT version FROM work.boards WHERE id = @b", ("b", _a.BoardId)),
        });
        edited.Status.Should().Be(HttpStatusCode.OK, edited.Text);

        // The payment settles: the same invitation works.
        await InvoiceEventAsync("invoice.paid", "evt_paid", "in_due", "paid", stops, 2);
        await Task.WhenAll(ApplyEventsAsync(), ApplyEventsAsync());
        var settled = await ReadAsync();
        settled.GetProperty("status").GetString().Should().Be("Active");
        settled.GetProperty("overdue").ValueKind.Should().Be(JsonValueKind.Null);
        var joined = await AcceptInvitationAsync(invitee);
        joined.Status.Should().Be(HttpStatusCode.OK, joined.Text);
        (await ActivateAsync(late)).Status.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task PayingOneOfTwoOwedInvoices_KeepsTheAccountOverdue_UntilTheOtherSettles()
    {
        await SeedSubscriptionAsync(_a);
        _clock.UtcNow = T0.AddDays(3);
        await InvoiceEventAsync("invoice.payment_failed", "evt_f1", "in_first", "open", T0);
        await InvoiceEventAsync("invoice.payment_failed", "evt_f2", "in_second", "open", T0.AddDays(1));
        await ApplyEventsAsync();
        (await SubscriptionAsync<string>("status")).Should().Be("PastDue");

        await InvoiceEventAsync("invoice.paid", "evt_p2", "in_second", "paid", T0.AddDays(2), 2);
        await ApplyEventsAsync();
        (await SubscriptionAsync<string>("status")).Should().Be("PastDue", "the first invoice is still owed");
        (await SubscriptionAsync<DateTime>("past_due_since")).Should().Be(T0.UtcDateTime, "the grace runs from the first failure");

        await InvoiceEventAsync("invoice.paid", "evt_p1", "in_first", "paid", T0.AddDays(2).AddMinutes(1), 2);
        await ApplyEventsAsync();
        (await SubscriptionAsync<string>("status")).Should().Be("Active");
        (await SubscriptionAsync<bool>("past_due_since IS NULL")).Should().BeTrue();
    }

    [Fact]
    public async Task AFailureReportedAfterItsPayment_DoesNotMakeAPaidAccountOverdue()
    {
        await SeedSubscriptionAsync(_a);
        _clock.UtcNow = T0.AddHours(1);
        await InvoiceEventAsync("invoice.paid", "evt_1_paid", "in_late", "paid", T0.AddMinutes(10), 2);
        await InvoiceEventAsync("invoice.payment_failed", "evt_9_fail", "in_late", "open", T0.AddMinutes(5));

        await ApplyEventsAsync();

        (await SubscriptionAsync<string>("status")).Should().Be("Active");
        (await ReceiptStatusAsync("evt_9_fail")).Should().Be("Superseded");
        (await ReadAsync()).GetProperty("overdue").ValueKind.Should().Be(JsonValueKind.Null);
    }
}
