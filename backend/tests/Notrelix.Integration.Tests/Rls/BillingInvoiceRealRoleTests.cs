using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.API;
using Notrelix.Application.Features.Billing.Events;
using Notrelix.Application.Features.Billing.Operations;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Application.Features.Billing.Webhooks;
using Notrelix.Domain.Billing.Customers;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Domain.Governance.Roles;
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
/// Invoices on the real database roles, end to end inside the backend: stored provider events become one invoice per provider
/// invoice whatever their order, the account reads its own invoices only, and paying or downloading one stores an operation the
/// worker settles against a fake provider. An invoice is paid only by a provider event, never by the answer to a payment attempt.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingInvoiceRealRoleTests : IAsyncLifetime
{
    private const string Function = "ops.request_billing_invoice_operation(uuid,uuid,uuid,uuid,text,uuid,timestamptz)";
    private const string CustomerA = "cus_inv_a";
    private const string CustomerB = "cus_inv_b";
    private const string PageUrl = "https://invoice.stripe.com/i/acct_1/test_1";
    private const string PdfUrl = "https://pay.stripe.com/invoice/acct_1/test_1/pdf?s=ap";
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    private readonly AppRoleTestContainer _fixture;
    private readonly MutableClock _clock = new(T0.AddHours(1));
    private readonly FakeInvoices _provider = new();
    private WebApplicationFactory<Program> _host = null!;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private int _sequence;

    public BillingInvoiceRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "billing-inv-a@example.com", "InvA", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "billing-inv-b@example.com", "InvB", "hash");
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _a);
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _b);
        await SeedCustomerAsync(_a, CustomerA);
        await SeedCustomerAsync(_b, CustomerB);
        _host = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString, new Dictionary<string, string?>
        {
            [BillingOperationProcessingOptions.SectionName + ":Enabled"] = "false",
            [BillingEventProcessingOptions.SectionName + ":Enabled"] = "false",
        }).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IBillingInvoiceProvider>();
            services.AddSingleton<IBillingInvoiceProvider>(_provider);
            services.RemoveAll<IDateTimeProvider>();
            services.AddSingleton<IDateTimeProvider>(_clock);
        }));
    }

    public async Task DisposeAsync()
    {
        _host.Dispose();
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "DROP TRIGGER IF EXISTS test_break ON billing.invoices; DROP FUNCTION IF EXISTS public.test_break(); DROP SEQUENCE IF EXISTS public.test_break_calls;",
            connection);
        await command.ExecuteNonQueryAsync();
    }

    private sealed class MutableClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = now;
    }

    private sealed class FakeInvoices : IBillingInvoiceProvider
    {
        public List<PayProviderInvoice> Payments { get; } = [];
        public List<string> Documents { get; } = [];

        public Task<BillingProviderResult<ProviderInvoiceState>> GetInvoiceStateAsync(string providerInvoiceId, CancellationToken cancellationToken) =>
            Task.FromResult(BillingProviderResult<ProviderInvoiceState>.Success(new("open")));
        public BillingProviderResult<ProviderInvoicePayment> Payment { get; set; } = BillingProviderResult<ProviderInvoicePayment>.Success(new(null));

        public Task<BillingProviderResult<ProviderInvoicePayment>> PayInvoiceAsync(PayProviderInvoice request, CancellationToken cancellationToken)
        {
            lock (Payments) Payments.Add(request);
            return Task.FromResult(Payment);
        }

        public Task<BillingProviderResult<ProviderHostedSession>> GetInvoiceDocumentAsync(string providerInvoiceId, CancellationToken cancellationToken)
        {
            lock (Documents) Documents.Add(providerInvoiceId);
            return Task.FromResult(BillingProviderResult<ProviderHostedSession>.Success(new(PdfUrl)));
        }
    }

    private async Task SeedCustomerAsync(AppRoleTenant tenant, string customerId)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        owner.BillingCustomers.Add(BillingCustomer.Create(tenant.AccountId, customerId, null, T0.AddDays(-31)));
        await owner.SaveChangesAsync();
    }

    private async Task SeedSubscriptionAsync(AppRoleTenant tenant, string providerSubscriptionId)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        var subscription = Subscription.Create(
            tenant.AccountId, PlanCatalogSeed.ProId, SubscriptionTier.Pro, T0.AddDays(-30), T0.AddDays(30), tenant.User.Id, T0.AddDays(-31));
        subscription.LinkProviderSubscription(providerSubscriptionId, null, T0.AddDays(-31));
        owner.Subscriptions.Add(subscription);
        await owner.SaveChangesAsync();
    }

    /// <summary>Stores one provider event of an invoice through the receipt function on the application login, the way the webhook does.</summary>
    private async Task ReceiveAsync(
        string type, string eventId, string invoiceId, string status, DateTimeOffset created, int attempts = 0,
        string customer = CustomerA, string? subscription = null, long total = 1_068_000, DateTimeOffset? issuedAt = null, DateTimeOffset? dueAt = null)
    {
        var issued = issuedAt ?? T0;
        var json = JsonSerializer.Serialize(new
        {
            id = eventId,
            type,
            created = created.ToUnixTimeSeconds(),
            data = new
            {
                @object = new
                {
                    @object = "invoice",
                    id = invoiceId,
                    number = "NTX-" + invoiceId,
                    customer,
                    status,
                    currency = "vnd",
                    created = issued.ToUnixTimeSeconds(),
                    attempt_count = attempts,
                    due_date = dueAt?.ToUnixTimeSeconds(),
                    customer_name = "Lumen Co",
                    subtotal = total,
                    total,
                    amount_due = total,
                    total_taxes = Array.Empty<object>(),
                    status_transitions = new { finalized_at = issued.ToUnixTimeSeconds(), paid_at = status == "paid" ? created.ToUnixTimeSeconds() : (long?)null },
                    parent = subscription is null ? null : new { subscription_details = new { subscription } },
                    lines = new
                    {
                        has_more = false,
                        data = new object[]
                        {
                            new
                            {
                                amount = total, description = "12 x Pro", quantity = 12, pricing = new { unit_amount_decimal = "89000" },
                                period = new { start = issued.ToUnixTimeSeconds(), end = issued.AddDays(30).ToUnixTimeSeconds() },
                            },
                            new { amount = 0, description = "Unused time on Free" },
                        },
                    },
                },
            },
        });
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT ops.record_billing_webhook_receipt(@id, @event, @providerType, @type, 'Received', @object, @raw::jsonb, @created, @received)", connection);
        command.Parameters.AddWithValue("id", Guid.NewGuid());
        command.Parameters.AddWithValue("event", eventId);
        command.Parameters.AddWithValue("providerType", type);
        command.Parameters.AddWithValue("type", BillingEventTypeMap.Map(type)!.Value.ToString());
        command.Parameters.AddWithValue("object", invoiceId);
        command.Parameters.AddWithValue("raw", json);
        command.Parameters.AddWithValue("created", created);
        // Stored a moment before the worker runs, in the order the test sends them.
        command.Parameters.AddWithValue("received", _clock.UtcNow.AddMinutes(-1).AddMilliseconds(_sequence++));
        (await command.ExecuteScalarAsync())!.ToString().Should().Be("Stored");
    }

    private async Task<BillingEventRunSummary> ApplyEventsAsync()
    {
        await using var scope = _host.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BillingEventRunner>().RunOnceAsync(100, CancellationToken.None);
    }

    private async Task<BillingOperationRunSummary> RunOperationsAsync()
    {
        await using var scope = _host.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BillingOperationRunner>().RunOnceAsync(20, CancellationToken.None);
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(User who, HttpMethod method, string url, object? body = null)
    {
        string token;
        using (var scope = _host.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = _host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var request = new HttpRequestMessage(method, url);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text).RootElement);
    }

    private static string Invoices(AppRoleTenant tenant, string rest = "") => $"/api/v1/workspaces/{tenant.WorkspaceId}/billing/invoices{rest}";

    private Task<(HttpStatusCode Status, JsonElement Body)> PayAsync(User who, AppRoleTenant tenant, Guid invoice, Guid operation) =>
        SendAsync(who, HttpMethod.Post, Invoices(tenant, $"/{invoice}/payments"), new { operationId = operation });

    private Task<(HttpStatusCode Status, JsonElement Body)> DocumentAsync(User who, AppRoleTenant tenant, Guid invoice, Guid operation) =>
        SendAsync(who, HttpMethod.Post, Invoices(tenant, $"/{invoice}/document"), new { operationId = operation });

    private async Task<T> OwnerScalarAsync<T>(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private Task<Guid> InvoiceIdAsync(string providerInvoiceId) =>
        OwnerScalarAsync<Guid>("SELECT id FROM billing.invoices WHERE provider_invoice_id = @p", ("p", providerInvoiceId));

    private Task<string> InvoiceStatusAsync(string providerInvoiceId) =>
        OwnerScalarAsync<string>("SELECT status FROM billing.invoices WHERE provider_invoice_id = @p", ("p", providerInvoiceId));

    private Task<long> InvoiceCountAsync() => OwnerScalarAsync<long>("SELECT count(*) FROM billing.invoices");

    private Task<Guid> ReceiptIdAsync(string eventId) =>
        OwnerScalarAsync<Guid>("SELECT id FROM billing.billing_events WHERE provider_event_id = @e", ("e", eventId));

    private Task<string> ReceiptStatusAsync(string eventId) =>
        OwnerScalarAsync<string>("SELECT status FROM billing.billing_events WHERE provider_event_id = @e", ("e", eventId));

    private Task<long> AuditCountAsync(AppRoleTenant tenant, string kind) => OwnerScalarAsync<long>(
        "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = @k", ("a", tenant.AccountId), ("k", kind));

    private Task<long> OperationCountAsync(AppRoleTenant tenant) =>
        OwnerScalarAsync<long>("SELECT count(*) FROM billing.billing_operations WHERE account_id = @a", ("a", tenant.AccountId));

    /// <summary>An open invoice of the tenant, recorded from its provider event.</summary>
    private async Task<Guid> OpenInvoiceAsync(string providerInvoiceId, string customer = CustomerA, DateTimeOffset? issuedAt = null)
    {
        await ReceiveAsync("invoice.finalized", "evt_open_" + providerInvoiceId, providerInvoiceId, "open", issuedAt ?? T0, customer: customer, issuedAt: issuedAt);
        await ApplyEventsAsync();
        return await InvoiceIdAsync(providerInvoiceId);
    }

    [Fact]
    public async Task AnIssuedThenPaidInvoice_IsOneRowWithItsLines_SettledOnce_AndReadByItsOwner()
    {
        await SeedSubscriptionAsync(_a, "sub_inv_1");
        await ReceiveAsync("invoice.finalized", "evt_f", "in_1", "open", T0, subscription: "sub_inv_1");
        await ReceiveAsync("invoice.paid", "evt_p", "in_1", "paid", T0.AddSeconds(2), 1, subscription: "sub_inv_1");
        await ReceiveAsync("invoice.paid", "evt_p_again", "in_1", "paid", T0.AddSeconds(2), 1, subscription: "sub_inv_1");

        (await ApplyEventsAsync()).Failed.Should().Be(0);

        (await InvoiceCountAsync()).Should().Be(1);
        (await AuditCountAsync(_a, "BillingInvoiceChanged")).Should().Be(1, "one settlement, however many events report it");
        (await OwnerScalarAsync<bool>("SELECT subscription_id IS NOT NULL FROM billing.invoices")).Should().BeTrue();

        var id = await InvoiceIdAsync("in_1");
        var list = await SendAsync(_a.User, HttpMethod.Get, Invoices(_a));
        var row = list.Body.GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;
        row.GetProperty("id").GetGuid().Should().Be(id);
        row.GetProperty("status").GetString().Should().Be("Paid");
        row.GetProperty("total").GetDecimal().Should().Be(1_068_000m);
        row.GetProperty("currency").GetString().Should().Be("VND");
        row.GetProperty("description").GetString().Should().Be("12 x Pro");
        row.GetProperty("lineCount").GetInt32().Should().Be(2);
        row.GetProperty("canPay").GetBoolean().Should().BeFalse();

        var detail = await SendAsync(_a.User, HttpMethod.Get, Invoices(_a, $"/{id}"));
        detail.Status.Should().Be(HttpStatusCode.OK);
        detail.Body.GetProperty("paidAt").GetDateTimeOffset().Should().Be(T0.AddSeconds(2));
        detail.Body.GetProperty("tax").ValueKind.Should().Be(JsonValueKind.Null, "no tax was reported and none is computed");
        var lines = detail.Body.GetProperty("lines").EnumerateArray().ToList();
        lines.Select(l => l.GetProperty("description").GetString()).Should().Equal("12 x Pro", "Unused time on Free");
        lines[0].GetProperty("unitAmount").GetDecimal().Should().Be(89_000m);
        lines[1].GetProperty("unitAmount").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task LateEvents_NeverReopenAPaidInvoice()
    {
        await SeedSubscriptionAsync(_a, "sub_inv_2");
        await ReceiveAsync("invoice.paid", "evt_1_paid", "in_2", "paid", T0.AddMinutes(10), 2, subscription: "sub_inv_2");
        await ReceiveAsync("invoice.payment_failed", "evt_9_failed", "in_2", "open", T0.AddMinutes(5), 1, subscription: "sub_inv_2");
        await ReceiveAsync("invoice.finalized", "evt_0_finalized", "in_2", "open", T0, subscription: "sub_inv_2");

        await ApplyEventsAsync();

        (await InvoiceStatusAsync("in_2")).Should().Be("Paid");
        (await InvoiceCountAsync()).Should().Be(1);
        (await ReceiptStatusAsync("evt_1_paid")).Should().Be("Processed");
        (await ReceiptStatusAsync("evt_9_failed")).Should().Be("Superseded");
        (await ReceiptStatusAsync("evt_0_finalized")).Should().Be("Superseded");
        (await OwnerScalarAsync<string>("SELECT status FROM billing.subscriptions WHERE account_id = @a", ("a", _a.AccountId))).Should().Be("Active");
        (await AuditCountAsync(_a, "BillingInvoiceChanged")).Should().Be(1);
    }

    [Fact]
    public async Task ASettlementOlderThanTheSubscriptionState_StillSettlesTheInvoice()
    {
        await SeedSubscriptionAsync(_a, "sub_inv_3");
        await OwnerScalarAsync<long>("""
            WITH moved AS (UPDATE billing.subscriptions SET last_applied_provider_created_at = @t, last_applied_provider_event_id = 'evt_later'
                            WHERE account_id = @a RETURNING 1)
            SELECT count(*) FROM moved
            """, ("a", _a.AccountId), ("t", T0.AddMinutes(30)));
        await ReceiveAsync("invoice.paid", "evt_before", "in_3", "paid", T0.AddMinutes(1), 1, subscription: "sub_inv_3");

        (await ApplyEventsAsync()).Applied.Should().Be(1);

        (await InvoiceStatusAsync("in_3")).Should().Be("Paid");
        (await ReceiptStatusAsync("evt_before")).Should().Be("Processed");
        (await OwnerScalarAsync<string>("SELECT last_applied_provider_event_id FROM billing.subscriptions WHERE account_id = @a", ("a", _a.AccountId)))
            .Should().Be("evt_later", "the subscription keeps its own order");
    }

    [Theory]
    [InlineData("sub_inv_card")] // the subscription already applied a later event
    [InlineData(null)] // an invoice of no subscription
    public async Task ThePaymentsOfAnInvoice_MarkAndClearTheDeclinedCard_WhateverTheSubscriptionApplied(string? subscription)
    {
        await SeedSubscriptionAsync(_a, "sub_inv_card");
        await OwnerScalarAsync<long>("""
            WITH moved AS (UPDATE billing.subscriptions SET last_applied_provider_created_at = @t, last_applied_provider_event_id = 'evt_later'
                            WHERE account_id = @a RETURNING 1),
                 card AS (INSERT INTO billing.payment_methods (id, account_id, workspace_id, provider, provider_method_id, last4, brand,
                                 expiry_month, expiry_year, status, is_default, created_at, version)
                          VALUES (gen_random_uuid(), @a, @w, 'Stripe', 'pm_declined', '4821', 'visa', 8, 2032, 'Active', true, @t, 1) RETURNING 1)
            SELECT (SELECT count(*) FROM moved) + (SELECT count(*) FROM card)
            """, ("a", _a.AccountId), ("w", _a.WorkspaceId), ("t", T0.AddMinutes(30)));
        const string declined = "SELECT count(*) FROM billing.payment_methods WHERE provider_method_id = 'pm_declined' AND declined_at IS NOT NULL";

        await ReceiveAsync("invoice.payment_failed", "evt_card_1", "in_card", "open", T0.AddMinutes(1), 1, subscription: subscription);
        (await ApplyEventsAsync()).Applied.Should().Be(1);
        (await OwnerScalarAsync<long>(declined)).Should().Be(1);

        await ReceiveAsync("invoice.paid", "evt_card_2", "in_card", "paid", T0.AddMinutes(2), 2, subscription: subscription);
        (await ApplyEventsAsync()).Applied.Should().Be(1);
        (await OwnerScalarAsync<long>(declined)).Should().Be(0);
    }

    [Fact]
    public async Task ConcurrentPasses_OverEventsOfOneNewInvoice_StoreItOnce_AndLoseNoEvent()
    {
        await ReceiveAsync("invoice.finalized", "evt_c1", "in_4", "open", T0);
        await ReceiveAsync("invoice.payment_failed", "evt_c2", "in_4", "open", T0.AddSeconds(1), 1);
        await ReceiveAsync("invoice.paid", "evt_c3", "in_4", "paid", T0.AddSeconds(2), 2);

        var passes = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ApplyEventsAsync()));

        passes.Sum(p => p.Failed).Should().Be(0);
        (await InvoiceCountAsync()).Should().Be(1);
        (await InvoiceStatusAsync("in_4")).Should().Be("Paid");
        (await OwnerScalarAsync<long>("SELECT count(*) FROM billing.billing_events WHERE status NOT IN ('Processed', 'Superseded')")).Should().Be(0);
    }

    [Fact]
    public async Task ATemporaryErrorOnce_IsTriedAgain_AndDoesNotUndoALaterEvent()
    {
        await ReceiveAsync("invoice.payment_failed", "evt_t1", "in_9", "open", T0, 1);
        await ReceiveAsync("invoice.paid", "evt_t2", "in_9", "paid", T0.AddSeconds(1), 2);
        await BreakInvoiceWritesAsync("40001", times: 1);

        var first = await ApplyEventsAsync();
        _clock.UtcNow = _clock.UtcNow.AddMinutes(1);
        var second = await ApplyEventsAsync();

        (first.Parked, first.Applied, first.Failed).Should().Be((1, 1, 0));
        second.Superseded.Should().Be(1, "the payment that settled the invoice is newer");
        (await InvoiceCountAsync()).Should().Be(1);
        (await InvoiceStatusAsync("in_9")).Should().Be("Paid");
        (await OwnerScalarAsync<long>(
            "SELECT count(*) FROM account.account_admin_changes WHERE kind = 'BillingInvoiceChanged'")).Should().Be(1);
    }

    [Fact]
    public async Task ATemporaryErrorEveryTime_EndsAsFailedAfterTheLimit_AndALastingOneAtOnce()
    {
        await ReceiveAsync("invoice.finalized", "evt_t3", "in_10", "open", T0);
        await BreakInvoiceWritesAsync("40001", times: int.MaxValue);

        for (var attempt = 1; attempt < BillingEventRunner.MaxParkAttempts; attempt++)
        {
            (await ApplyEventsAsync()).Parked.Should().Be(1, $"attempt {attempt}");
            _clock.UtcNow = _clock.UtcNow.AddSeconds(attempt * BillingEventRunner.ParkBackoffSeconds + 1);
        }

        (await ApplyEventsAsync()).Failed.Should().Be(1);
        (await ReceiptStatusAsync("evt_t3")).Should().Be("Failed");

        await BreakInvoiceWritesAsync("23514", times: int.MaxValue);
        await ReceiveAsync("invoice.finalized", "evt_t4", "in_11", "open", T0);
        (await ApplyEventsAsync()).Failed.Should().Be(1);
        (await ReceiptStatusAsync("evt_t4")).Should().Be("Failed");
    }

    /// <summary>Makes the first <paramref name="times"/> writes of an invoice raise this database error.</summary>
    private async Task BreakInvoiceWritesAsync(string sqlState, int times)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        // A sequence keeps counting through the rollback of the failed write.
        await using var command = new NpgsqlCommand($"""
            DROP TRIGGER IF EXISTS test_break ON billing.invoices;
            DROP SEQUENCE IF EXISTS public.test_break_calls;
            CREATE SEQUENCE public.test_break_calls;
            CREATE OR REPLACE FUNCTION public.test_break() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER AS $$
            BEGIN
                IF nextval('public.test_break_calls') <= {times} THEN RAISE EXCEPTION 'broken for a test' USING ERRCODE = '{sqlState}'; END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER test_break BEFORE INSERT ON billing.invoices FOR EACH ROW EXECUTE FUNCTION public.test_break();
            """, connection);
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task AWorker_ThatSawTheInvoiceEarlier_ReadsItAgain_AfterAnotherWorkerChangedIt()
    {
        await ReceiveAsync("invoice.finalized", "evt_s1", "in_8", "open", T0);
        await ReceiveAsync("invoice.payment_failed", "evt_s2", "in_8", "open", T0.AddSeconds(1), 1);
        await ReceiveAsync("invoice.paid", "evt_s3", "in_8", "paid", T0.AddSeconds(2), 2);

        // Two workers take the events of one invoice in turn, each keeping its own scope for the whole pass.
        await using var first = _host.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        await using var second = _host.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        var one = first.ServiceProvider.GetRequiredService<IBillingEventStore>();
        var other = second.ServiceProvider.GetRequiredService<IBillingEventStore>();

        await one.ApplyAsync(await ReceiptIdAsync("evt_s1"), CancellationToken.None);
        await other.ApplyAsync(await ReceiptIdAsync("evt_s2"), CancellationToken.None);
        await one.ApplyAsync(await ReceiptIdAsync("evt_s3"), CancellationToken.None);

        (await InvoiceStatusAsync("in_8")).Should().Be("Paid");
        (await ReceiptStatusAsync("evt_s3")).Should().Be("Processed");
    }

    [Fact]
    public async Task AFailedPayment_KeepsTheInvoicePayable_MarksTheSubscriptionPastDue_AndTouchesNoProductData()
    {
        await SeedSubscriptionAsync(_a, "sub_inv_5");
        var workspaces = await OwnerScalarAsync<string>("SELECT md5(string_agg(w::text, '' ORDER BY w.id)) FROM workspace.workspaces w");
        await ReceiveAsync("invoice.payment_failed", "evt_fail", "in_5", "open", T0, 1, subscription: "sub_inv_5");

        await ApplyEventsAsync();

        var detail = await SendAsync(_a.User, HttpMethod.Get, Invoices(_a, $"/{await InvoiceIdAsync("in_5")}"));
        detail.Body.GetProperty("status").GetString().Should().Be("Open");
        detail.Body.GetProperty("lastPaymentFailedAt").GetDateTimeOffset().Should().Be(T0);
        detail.Body.GetProperty("canPay").GetBoolean().Should().BeTrue();
        (await OwnerScalarAsync<string>("SELECT status FROM billing.subscriptions WHERE account_id = @a", ("a", _a.AccountId))).Should().Be("PastDue");
        (await OwnerScalarAsync<string>("SELECT md5(string_agg(w::text, '' ORDER BY w.id)) FROM workspace.workspaces w")).Should().Be(workspaces);
    }

    [Fact]
    public async Task AnInvoice_OfAnUnknownCustomer_Waits_AndOneOfAnUnknownSubscription_IsStillRecorded()
    {
        await ReceiveAsync("invoice.finalized", "evt_nobody", "in_6", "open", T0, customer: "cus_nobody");
        await ReceiveAsync("invoice.paid", "evt_early", "in_7", "paid", T0, 1, subscription: "sub_not_known_yet");

        await ApplyEventsAsync();

        (await ReceiptStatusAsync("evt_nobody")).Should().Be("Parked");
        (await ReceiptStatusAsync("evt_early")).Should().Be("Parked", "its subscription is waited for");
        (await InvoiceCountAsync()).Should().Be(1);
        (await InvoiceStatusAsync("in_7")).Should().Be("Paid", "money received is recorded now");

        await SeedSubscriptionAsync(_a, "sub_not_known_yet");
        _clock.UtcNow = _clock.UtcNow.AddHours(1);
        await ApplyEventsAsync();
        (await ReceiptStatusAsync("evt_early")).Should().Be("Processed");
        (await OwnerScalarAsync<bool>("SELECT subscription_id IS NOT NULL FROM billing.invoices WHERE provider_invoice_id = 'in_7'")).Should().BeTrue();
        (await AuditCountAsync(_a, "BillingInvoiceChanged")).Should().Be(1, "the retry settles nothing twice");
    }

    [Fact]
    public async Task VoidedAndUncollectible_FollowTheProvider()
    {
        await OpenInvoiceAsync("in_8");
        await OpenInvoiceAsync("in_9");
        await ReceiveAsync("invoice.voided", "evt_void", "in_8", "void", T0.AddMinutes(1));
        await ReceiveAsync("invoice.marked_uncollectible", "evt_unc", "in_9", "uncollectible", T0.AddMinutes(1), 4);

        await ApplyEventsAsync();

        (await InvoiceStatusAsync("in_8")).Should().Be("Void");
        (await InvoiceStatusAsync("in_9")).Should().Be("Uncollectible");
        (await PayAsync(_a.User, _a, await InvoiceIdAsync("in_8"), Guid.NewGuid())).Status.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task TheList_IsNewestFirst_PagedWithoutGapsOrRepeats_AndHoldsNoOtherAccount()
    {
        for (var i = 0; i < 5; i++)
            await OpenInvoiceAsync($"in_p{i}", issuedAt: T0.AddMinutes(i < 3 ? 0 : i));
        await OpenInvoiceAsync("in_other", CustomerB, T0.AddMinutes(9));

        var seen = new List<(DateTimeOffset At, string Number)>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var page = await SendAsync(_a.User, HttpMethod.Get, Invoices(_a, $"?limit=2{(cursor is null ? "" : "&cursor=" + cursor)}"));
            page.Status.Should().Be(HttpStatusCode.OK);
            seen.AddRange(page.Body.GetProperty("items").EnumerateArray().Select(i => (i.GetProperty("issuedAt").GetDateTimeOffset(), i.GetProperty("number").GetString()!)));
            cursor = page.Body.GetProperty("nextCursor").GetString();
            pages++;
        }
        while (cursor is not null && pages < 10);

        pages.Should().Be(3);
        seen.Select(s => s.Number).Should().BeEquivalentTo("NTX-in_p0", "NTX-in_p1", "NTX-in_p2", "NTX-in_p3", "NTX-in_p4");
        seen.Select(s => s.At).Should().BeInDescendingOrder();
        (await SendAsync(_a.User, HttpMethod.Get, Invoices(_a, "?cursor=nonsense"))).Status.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AnInvoiceOfAnotherAccount_AnswersLikeAnUnknownOne_OnEveryCall_AndStoresNothing()
    {
        var foreign = await OpenInvoiceAsync("in_b", CustomerB);
        var unknown = Guid.NewGuid();

        foreach (var call in new Func<Guid, Task<(HttpStatusCode Status, JsonElement Body)>>[]
        {
            id => SendAsync(_a.User, HttpMethod.Get, Invoices(_a, $"/{id}")),
            id => PayAsync(_a.User, _a, id, Guid.NewGuid()),
            id => DocumentAsync(_a.User, _a, id, Guid.NewGuid()),
        })
        {
            var other = await call(foreign);
            var none = await call(unknown);
            other.Status.Should().Be(HttpStatusCode.NotFound);
            none.Status.Should().Be(HttpStatusCode.NotFound);
            Shape(other.Body).Should().Be(Shape(none.Body));
        }

        (await OperationCountAsync(_a)).Should().Be(0);
        (await OperationCountAsync(_b)).Should().Be(0);

        static string Shape(JsonElement body) => string.Join('|', body.EnumerateObject()
            .Where(p => p.Name is not ("traceId" or "instance" or "requestId" or "correlationId" or "timestamp"))
            .Select(p => p.Name + "=" + p.Value.GetRawText()));
    }

    [Fact]
    public async Task ADoubleClick_MakesOneAttempt_WhichStaysPendingUntilTheProviderReportsThePayment()
    {
        var invoice = await OpenInvoiceAsync("in_pay");

        var clicks = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PayAsync(_a.User, _a, invoice, Guid.NewGuid())));

        clicks.Should().OnlyContain(c => c.Status == HttpStatusCode.OK);
        var operation = clicks.Select(c => c.Body.GetProperty("id").GetGuid()).Distinct().Should().ContainSingle().Subject;
        (await RunOperationsAsync()).Succeeded.Should().Be(1);
        _provider.Payments.Should().ContainSingle().Which.Should().Be(new PayProviderInvoice($"notrelix-billing-operation-{operation:D}", "in_pay"));
        (await AuditCountAsync(_a, "BillingInvoicePaymentRequested")).Should().Be(1);

        // The provider took the attempt; the invoice is not paid yet and a third click makes no second attempt.
        (await InvoiceStatusAsync("in_pay")).Should().Be("Open");
        var waiting = await SendAsync(_a.User, HttpMethod.Get, Invoices(_a, $"/{invoice}"));
        waiting.Body.GetProperty("paymentPending").GetBoolean().Should().BeTrue();
        waiting.Body.GetProperty("canPay").GetBoolean().Should().BeFalse();
        (await PayAsync(_a.User, _a, invoice, Guid.NewGuid())).Body.GetProperty("id").GetGuid().Should().Be(operation);

        await ReceiveAsync("invoice.paid", "evt_settled", "in_pay", "paid", T0.AddHours(1), 1);
        await ApplyEventsAsync();
        var paid = await SendAsync(_a.User, HttpMethod.Get, Invoices(_a, $"/{invoice}"));
        paid.Body.GetProperty("status").GetString().Should().Be("Paid");
        paid.Body.GetProperty("paymentPending").GetBoolean().Should().BeFalse();
        (await PayAsync(_a.User, _a, invoice, Guid.NewGuid())).Status.Should().Be(HttpStatusCode.Conflict, "there is nothing left to pay");
        (await OperationCountAsync(_a)).Should().Be(1);
    }

    [Fact]
    public async Task ADeclinedAttempt_IsFinal_AndTheNextClickIsANewOne()
    {
        var invoice = await OpenInvoiceAsync("in_dec");
        _provider.Payment = BillingProviderResult<ProviderInvoicePayment>.Failure(BillingProviderErrors.Declined, retryable: false);
        var first = Guid.NewGuid();
        await PayAsync(_a.User, _a, invoice, first);
        await RunOperationsAsync();

        var read = await SendAsync(_a.User, HttpMethod.Get, $"/api/v1/workspaces/{_a.WorkspaceId}/billing/operations/{first}");
        read.Body.GetProperty("status").GetString().Should().Be("Failed");
        read.Body.GetProperty("errorCode").GetString().Should().Be("billing.provider.declined");

        _provider.Payment = BillingProviderResult<ProviderInvoicePayment>.Success(new(PageUrl));
        var second = Guid.NewGuid();
        (await PayAsync(_a.User, _a, invoice, second)).Body.GetProperty("id").GetGuid().Should().Be(second);
        await RunOperationsAsync();
        var page = await SendAsync(_a.User, HttpMethod.Get, $"/api/v1/workspaces/{_a.WorkspaceId}/billing/operations/{second}");
        page.Body.GetProperty("url").GetString().Should().Be(PageUrl, "the bank wants the person on the provider's page");
        _provider.Payments.Select(p => p.IdempotencyKey).Distinct().Should().HaveCount(2);
    }

    [Fact]
    public async Task AnAttemptWithNoResult_StopsAnsweringAfterAnHour_OrWhenTheProviderReportsAFailure()
    {
        var invoice = await OpenInvoiceAsync("in_wait");
        var first = Guid.NewGuid();
        await PayAsync(_a.User, _a, invoice, first);
        await RunOperationsAsync();
        var requested = _clock.UtcNow;

        _clock.UtcNow = requested.AddMinutes(59);
        (await PayAsync(_a.User, _a, invoice, Guid.NewGuid())).Body.GetProperty("id").GetGuid().Should().Be(first);
        _clock.UtcNow = requested.AddMinutes(60);
        (await SendAsync(_a.User, HttpMethod.Get, Invoices(_a, $"/{invoice}"))).Body.GetProperty("canPay").GetBoolean().Should().BeTrue();
        var second = Guid.NewGuid();
        (await PayAsync(_a.User, _a, invoice, second)).Body.GetProperty("id").GetGuid().Should().Be(second, "the read and the function share one rule");
        await RunOperationsAsync();

        await ReceiveAsync("invoice.payment_failed", "evt_async_fail", "in_wait", "open", _clock.UtcNow.AddMinutes(1), 1);
        await ApplyEventsAsync();
        _clock.UtcNow = _clock.UtcNow.AddMinutes(2);
        (await SendAsync(_a.User, HttpMethod.Get, Invoices(_a, $"/{invoice}"))).Body.GetProperty("canPay").GetBoolean().Should().BeTrue();
        var third = Guid.NewGuid();
        (await PayAsync(_a.User, _a, invoice, third)).Body.GetProperty("id").GetGuid().Should().Be(third);
    }

    [Fact]
    public async Task ADocumentLink_IsFreshPerRequest_Audited_AndHandedOnlyToWhoAsked()
    {
        var invoice = await OpenInvoiceAsync("in_doc");
        var viewer = await InvoiceViewerAsync();
        var first = Guid.NewGuid();

        (await DocumentAsync(viewer, _a, invoice, first)).Status.Should().Be(HttpStatusCode.OK);
        await RunOperationsAsync();
        var url = $"/api/v1/workspaces/{_a.WorkspaceId}/billing/operations/{first}";
        (await SendAsync(viewer, HttpMethod.Get, url)).Body.GetProperty("url").GetString().Should().Be(PdfUrl);
        (await SendAsync(_a.User, HttpMethod.Get, url)).Body.GetProperty("url").ValueKind.Should().Be(JsonValueKind.Null);

        _clock.UtcNow = _clock.UtcNow.AddMinutes(16);
        (await SendAsync(viewer, HttpMethod.Get, url)).Body.GetProperty("url").ValueKind.Should().Be(JsonValueKind.Null, "the link expired");
        (await DocumentAsync(viewer, _a, invoice, Guid.NewGuid())).Status.Should().Be(HttpStatusCode.OK);
        await RunOperationsAsync();

        _provider.Documents.Should().Equal("in_doc", "in_doc");
        (await AuditCountAsync(_a, "BillingInvoiceDocumentRequested")).Should().Be(2);
    }

    /// <summary>A Member who holds ViewBilling through a custom role the Owner made so that its holders can see invoices.</summary>
    private async Task<User> InvoiceViewerAsync()
    {
        var viewer = await AppRoleMembers.AddAsync(_fixture, _a, "Viewer", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        var role = CustomRole.Create(_a.AccountId, "Invoice viewer", null, CustomRoleBase.Member, ["ViewBilling"], [], _a.User.Id, DateTimeOffset.UtcNow);
        owner.CustomRoles.Add(role);
        owner.MemberRoleAssignments.Add(MemberRoleAssignment.Create(_a.AccountId, _a.WorkspaceId, viewer.Id, role.Id, DateTimeOffset.UtcNow));
        await owner.SaveChangesAsync();
        return viewer;
    }

    [Fact]
    public async Task WhoOnlyReadsBilling_SeesInvoices_ButMayNotPay()
    {
        var invoice = await OpenInvoiceAsync("in_view");
        var viewer = await InvoiceViewerAsync();

        var list = await SendAsync(viewer, HttpMethod.Get, Invoices(_a));
        list.Body.GetProperty("items")[0].GetProperty("canPay").GetBoolean().Should().BeFalse();
        (await SendAsync(_a.User, HttpMethod.Get, Invoices(_a))).Body.GetProperty("items")[0].GetProperty("canPay").GetBoolean().Should().BeTrue();
        (await PayAsync(viewer, _a, invoice, Guid.NewGuid())).Status.Should().Be(HttpStatusCode.Forbidden);
        (await OperationCountAsync(_a)).Should().Be(0);
    }

    [Fact]
    public async Task AWorkspaceAdminAndAStranger_AreRefusedOnEveryInvoiceCall()
    {
        var invoice = await OpenInvoiceAsync("in_priv");
        var admin = await AppRoleMembers.AddAsync(_fixture, _a, "Adm", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");

        foreach (var who in new[] { admin, _b.User })
        {
            foreach (var refused in new[]
            {
                await SendAsync(who, HttpMethod.Get, Invoices(_a)),
                await SendAsync(who, HttpMethod.Get, Invoices(_a, $"/{invoice}")),
                await PayAsync(who, _a, invoice, Guid.NewGuid()),
                await DocumentAsync(who, _a, invoice, Guid.NewGuid()),
            })
                refused.Status.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        }

        (await OperationCountAsync(_a)).Should().Be(0);
    }

    [Fact]
    public async Task OnlyTheApplicationLoginExecutesTheFunction_AndItWritesNoInvoice()
    {
        (await OwnerScalarAsync<bool>("SELECT has_function_privilege('notrelix_app', @f, 'EXECUTE')", ("f", Function))).Should().BeTrue();
        foreach (var login in new[] { "notrelix_worker", "notrelix_auth" })
            (await OwnerScalarAsync<bool>("SELECT has_function_privilege(@r, @f, 'EXECUTE')", ("r", login), ("f", Function))).Should().BeFalse();
        (await OwnerScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM pg_proc p, unnest(p.proacl) a WHERE p.oid = CAST(@f AS regprocedure) AND a::text LIKE '=%')", ("f", Function)))
            .Should().BeFalse("the function is not executable by PUBLIC");
        foreach (var table in new[] { "billing.invoices", "billing.invoice_line_items" })
        {
            foreach (var privilege in new[] { "INSERT", "UPDATE", "DELETE" })
                (await OwnerScalarAsync<bool>("SELECT has_table_privilege('notrelix_app', @t, @p)", ("t", table), ("p", privilege))).Should().BeFalse();
        }
    }

    [Fact]
    public async Task TheFunction_RefusesAScopeThatIsNotTheRequests()
    {
        var invoice = await OpenInvoiceAsync("in_scope");
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT outcome FROM ops.request_billing_invoice_operation(@a, @w, @u, @o, 'InvoicePayment', @i, @t)", connection);
        command.Parameters.AddWithValue("a", _a.AccountId);
        command.Parameters.AddWithValue("w", _a.WorkspaceId);
        command.Parameters.AddWithValue("u", _a.User.Id);
        command.Parameters.AddWithValue("o", Guid.NewGuid());
        command.Parameters.AddWithValue("i", invoice);
        command.Parameters.AddWithValue("t", T0);

        var act = () => command.ExecuteScalarAsync();

        (await act.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("42501", "a call with no request scope is refused");
        (await OperationCountAsync(_a)).Should().Be(0);
    }
}
