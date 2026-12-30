using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.API;
using Notrelix.Application.Features.Billing.Events;
using Notrelix.Application.Features.Billing.PaymentMethods;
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
/// Payment methods end to end inside the server: the HTTP requests run through the whole pipeline on the application login, and
/// the provider's events are applied on the worker login. The provider is a fake that keeps cards the way the real one does, so
/// the tests can compare the two sides after a success, a refusal and an outage. No call reaches Stripe.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingPaymentMethodFlowRealRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private const string CustomerId = "cus_pm_flow_1";
    private const string SubscriptionId = "sub_pm_flow_1";
    private const string SetupId = "cs_test_flow1";

    private readonly AppRoleTestContainer _fixture;
    private readonly FakeCards _provider = new();
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private WebApplicationFactory<Program> _factory = null!;

    public BillingPaymentMethodFlowRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "pm-flow-a@example.com", "FlowA", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "pm-flow-b@example.com", "FlowB", "hash");
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _a);
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _b);
        _factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString, new Dictionary<string, string?>
        {
            [BillingEventProcessingOptions.SectionName + ":Enabled"] = "false",
            [BillingOperationProcessingOptions.SectionName + ":Enabled"] = "false",
            [PaymentMethodNoticeOptions.SectionName + ":Enabled"] = "false",
            ["Billing:Lifecycle:Enabled"] = "false",
        }).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IPaymentMethodProvider>();
            services.AddSingleton<IPaymentMethodProvider>(_provider);
        }));
        _ = _factory.Services; // the host start seeds the plan catalog

        await using var owner = OwnerContext();
        owner.BillingCustomers.Add(BillingCustomer.Create(_a.AccountId, CustomerId, null, T0));
        await owner.SaveChangesAsync();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    /// <summary>The provider's side: its cards, its default per customer and per subscription, and an outage switch.</summary>
    private sealed class FakeCards : IPaymentMethodProvider
    {
        public List<ProviderCard> Cards { get; } = [];
        public string? CustomerDefault { get; set; }
        public string? SubscriptionDefault { get; set; }
        public string? LastSubscription { get; private set; }
        public (string Code, bool Retryable)? Outage { get; set; }
        public int Reads { get; private set; }

        private BillingProviderResult<T> Answer<T>(Func<T> act) where T : class => Outage is { } o
            ? BillingProviderResult<T>.Failure(o.Code, o.Retryable)
            : BillingProviderResult<T>.Success(act());

        public Task<BillingProviderResult<ProviderSetupSession>> CreateSetupSessionAsync(CreateProviderSetupSession request, CancellationToken cancellationToken) =>
            Task.FromResult(Answer(() => new ProviderSetupSession("https://checkout.stripe.com/c/pay/" + Guid.NewGuid().ToString("N"))));

        public Task<BillingProviderResult<ProviderSetupOutcome>> ReadSetupAsync(string setupSessionId, CancellationToken cancellationToken) =>
            Task.FromResult(Answer(() => new ProviderSetupOutcome(CustomerId, true, Cards[0])));

        public Task<BillingProviderResult<ProviderCards>> ReadCardsAsync(string providerCustomerId, string? providerSubscriptionId, CancellationToken cancellationToken)
        {
            Reads++;
            return Task.FromResult(Answer(() => new ProviderCards(
                Cards.ToList(), (providerSubscriptionId is null ? null : SubscriptionDefault) ?? CustomerDefault)));
        }

        public Task<BillingProviderResult<ProviderDone>> SetDefaultAsync(SetProviderDefaultMethod request, CancellationToken cancellationToken) =>
            Task.FromResult(Answer(() =>
            {
                CustomerDefault = request.MethodId;
                LastSubscription = request.ProviderSubscriptionId;
                if (request.ProviderSubscriptionId is not null) SubscriptionDefault = request.MethodId;
                return ProviderDone.Instance;
            }));

        public Task<BillingProviderResult<ProviderDone>> DetachAsync(string methodId, CancellationToken cancellationToken) =>
            Task.FromResult(Answer(() =>
            {
                Cards.RemoveAll(c => c.MethodId == methodId);
                return ProviderDone.Instance;
            }));
    }

    private static ProviderCard Card(string id, string last4, int year = 2028) => new(id, "visa", last4, 8, year);

    private ApplicationDbContext OwnerContext()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        return _fixture.CreateOwnerContext(system);
    }

    private string Url(string path = "") => $"/api/v1/workspaces/{_a.WorkspaceId}/billing/payment-methods{path}";

    private async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(User who, HttpMethod method, string url, object? body = null)
    {
        string token;
        using (var scope = _factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var request = new HttpRequestMessage(method, url);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text).RootElement);
    }

    private sealed record Row(string Method, string Status, bool IsDefault, int Year, Guid WorkspaceId);

    private async Task<List<Row>> RowsAsync(Guid accountId)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT provider_method_id, status, is_default, expiry_year, workspace_id FROM billing.payment_methods WHERE account_id = @a ORDER BY provider_method_id",
            connection);
        command.Parameters.AddWithValue("a", accountId);
        var rows = new List<Row>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add(new(reader.GetString(0), reader.GetString(1), reader.GetBoolean(2), reader.GetInt32(3), reader.GetGuid(4)));
        return rows;
    }

    private async Task<string> DefaultAsync() => (await RowsAsync(_a.AccountId)).Single(r => r.IsDefault).Method;

    private async Task SeedSubscriptionAsync(string? providerId = SubscriptionId)
    {
        await using var owner = OwnerContext();
        var subscription = Subscription.Create(
            _a.AccountId, PlanCatalogSeed.ProId, SubscriptionTier.Pro, T0.AddDays(-5), T0.AddDays(25), _a.User.Id, T0.AddDays(-5));
        if (providerId is not null) subscription.LinkProviderSubscription(providerId, null, T0.AddDays(-5));
        owner.Subscriptions.Add(subscription);
        await owner.SaveChangesAsync();
    }

    /// <summary>Stores a delivery through the webhook's own store, so the payload and the type are the ones production keeps.</summary>
    private async Task DeliverAsync(string eventId, string type, string objectJson, string previous = "{}")
    {
        var created = DateTimeOffset.UtcNow;
        var raw = $$$"""{"id":"{{{eventId}}}","type":"{{{type}}}","created":{{{created.ToUnixTimeSeconds()}}},"data":{"object":{{{objectJson}}},"previous_attributes":{{{previous}}}}}""";
        await using var scope = _factory.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<IBillingWebhookReceiptStore>()
            .StoreAsync(new VerifiedBillingEvent(eventId, type, created, null, raw), CancellationToken.None);
        stored.Should().Be(BillingReceiptOutcome.Stored);
    }

    private async Task<BillingEventRunSummary> ApplyEventsAsync()
    {
        await using var scope = _factory.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BillingEventRunner>().RunOnceAsync(100, CancellationToken.None);
    }

    private static string Attached(string method) =>
        $$"""{"id":"{{method}}","object":"payment_method","customer":"{{CustomerId}}","billing_details":{"email":"lan@example.com"} }""";

    private async Task AddThroughProviderAsync(string eventId, params ProviderCard[] cards)
    {
        _provider.Cards.AddRange(cards);
        await DeliverAsync(eventId, "payment_method.attached", Attached(cards[^1].MethodId));
        (await ApplyEventsAsync()).Applied.Should().Be(1);
    }

    [Fact]
    public async Task TheOwnerAddsAFirstCard_ItBecomesTheDefaultOnBothSides_AndConfirmingAgainChangesNothing()
    {
        _provider.Cards.Add(Card("pm_one", "4821"));

        var start = await SendAsync(_a.User, HttpMethod.Post, Url("/setups"));
        var confirm = await SendAsync(_a.User, HttpMethod.Post, Url("/setups/confirm"), new { setupId = SetupId });
        var again = await SendAsync(_a.User, HttpMethod.Post, Url("/setups/confirm"), new { setupId = SetupId });

        start.Status.Should().Be(HttpStatusCode.OK, start.Body.ToString());
        start.Body.GetProperty("url").GetString().Should().StartWith("https://checkout.stripe.com/");
        confirm.Status.Should().Be(HttpStatusCode.OK, confirm.Body.ToString());
        confirm.Body.GetProperty("canManage").GetBoolean().Should().BeTrue();
        again.Body.GetProperty("items").GetArrayLength().Should().Be(1);
        (await DefaultAsync()).Should().Be("pm_one");
        _provider.CustomerDefault.Should().Be("pm_one");
    }

    [Fact]
    public async Task TwoStarts_GiveTwoAddresses_AndNoneIsStored()
    {
        var first = await SendAsync(_a.User, HttpMethod.Post, Url("/setups"));
        var second = await SendAsync(_a.User, HttpMethod.Post, Url("/setups"));

        first.Body.GetProperty("url").GetString().Should().NotBe(second.Body.GetProperty("url").GetString());
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM billing.billing_operations WHERE account_id = @a", connection);
        command.Parameters.AddWithValue("a", _a.AccountId);
        (await command.ExecuteScalarAsync()).Should().Be(0L);
    }

    [Theory]
    [InlineData(BillingProviderErrors.Unavailable, true, HttpStatusCode.TooManyRequests, "billing.payments.unavailable")]
    [InlineData(BillingProviderErrors.Rejected, false, HttpStatusCode.BadRequest, "billing.payments.provider-rejected")]
    public async Task AProviderFailure_ChangesNothingHere_AndTheSameRequestWorksLater(
        string code, bool retryable, HttpStatusCode status, string rule)
    {
        await SeedSubscriptionAsync();
        _provider.CustomerDefault = "pm_one";
        await AddThroughProviderAsync("evt_seed", Card("pm_one", "4821"), Card("pm_two", "4444"));
        var before = await RowsAsync(_a.AccountId);
        var list = await SendAsync(_a.User, HttpMethod.Get, Url());
        var ids = list.Body.GetProperty("items").EnumerateArray().ToDictionary(i => i.GetProperty("last4").GetString()!, i => i.GetProperty("id").GetGuid());

        _provider.Outage = (code, retryable);
        var failedDefault = await SendAsync(_a.User, HttpMethod.Put, Url($"/{ids["4444"]}/default"), new { });
        var failedRemoval = await SendAsync(_a.User, HttpMethod.Delete, Url($"/{ids["4821"]}"));

        foreach (var failed in new[] { failedDefault, failedRemoval })
        {
            failed.Status.Should().Be(status, failed.Body.ToString());
            failed.Body.GetProperty("ruleCode").GetString().Should().Be(rule);
        }
        (await RowsAsync(_a.AccountId)).Should().Equal(before, "the page keeps showing what the provider charges");

        _provider.Outage = null;
        (await SendAsync(_a.User, HttpMethod.Put, Url($"/{ids["4444"]}/default"), new { })).Status.Should().Be(HttpStatusCode.NoContent);
        (await DefaultAsync()).Should().Be("pm_two");
        _provider.SubscriptionDefault.Should().Be("pm_two", "the subscription's own card is the one that is charged");
        (await SendAsync(_a.User, HttpMethod.Delete, Url($"/{ids["4821"]}"))).Status.Should().Be(HttpStatusCode.NoContent);
        _provider.Cards.Select(c => c.MethodId).Should().Equal("pm_two");
    }

    [Fact]
    public async Task APersonWhoOnlyReadsBilling_SeesTheCards_AndChangesNone_AndAnAdminSeesNothing()
    {
        await AddThroughProviderAsync("evt_seed", Card("pm_one", "4821"));
        var before = await RowsAsync(_a.AccountId);
        var admin = await AppRoleMembers.AddAsync(_fixture, _a, "Adm", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");
        var viewer = await AppRoleMembers.AddAsync(_fixture, _a, "Viewer", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        await using (var owner = OwnerContext())
        {
            var role = CustomRole.Create(_a.AccountId, "Invoice viewer", null, CustomRoleBase.Member, ["ViewBilling"], [], _a.User.Id, DateTimeOffset.UtcNow);
            owner.CustomRoles.Add(role);
            owner.MemberRoleAssignments.Add(MemberRoleAssignment.Create(_a.AccountId, _a.WorkspaceId, viewer.Id, role.Id, DateTimeOffset.UtcNow));
            await owner.SaveChangesAsync();
        }

        var seen = await SendAsync(viewer, HttpMethod.Get, Url());
        seen.Status.Should().Be(HttpStatusCode.OK, seen.Body.ToString());
        seen.Body.GetProperty("canManage").GetBoolean().Should().BeFalse();
        var id = seen.Body.GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid();

        (await SendAsync(admin, HttpMethod.Get, Url())).Status.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        foreach (var who in new[] { viewer, admin, _b.User })
        {
            var answers = new[]
            {
                await SendAsync(who, HttpMethod.Post, Url("/setups")),
                await SendAsync(who, HttpMethod.Post, Url("/setups/confirm"), new { setupId = SetupId }),
                await SendAsync(who, HttpMethod.Put, Url($"/{id}/default"), new { }),
                await SendAsync(who, HttpMethod.Delete, Url($"/{id}")),
            };
            answers.Should().OnlyContain(r => r.Status == HttpStatusCode.Forbidden || r.Status == HttpStatusCode.NotFound);
        }
        (await RowsAsync(_a.AccountId)).Should().Equal(before);
    }

    [Fact]
    public async Task CardsChangedOnTheProvidersPages_AreMirrored_Added_Renewed_MadeDefault_AndRemoved()
    {
        await AddThroughProviderAsync("evt_add", Card("pm_one", "4821"));
        (await RowsAsync(_a.AccountId)).Should().Equal(new Row("pm_one", "Active", false, 2028, _a.WorkspaceId));

        _provider.Cards[0] = Card("pm_one", "4821", year: 2031);
        _provider.Cards.Add(Card("pm_two", "4444"));
        _provider.CustomerDefault = "pm_two";
        await DeliverAsync("evt_default", "customer.updated", $$"""{"id":"{{CustomerId}}","object":"customer","email":"lan@example.com"}""");
        await ApplyEventsAsync();
        (await RowsAsync(_a.AccountId)).Should().Equal(
            new Row("pm_one", "Active", false, 2031, _a.WorkspaceId), new Row("pm_two", "Active", true, 2028, _a.WorkspaceId));

        _provider.Cards.RemoveAll(c => c.MethodId == "pm_two");
        _provider.CustomerDefault = null;
        await DeliverAsync("evt_remove", "payment_method.detached",
            """{"id":"pm_two","object":"payment_method","customer":null}""", $$"""{"customer":"{{CustomerId}}"}""");
        // A late copy of an earlier fact: what counts is what the provider holds now, not the order of the events.
        await DeliverAsync("evt_late", "payment_method.attached", Attached("pm_two"));
        (await ApplyEventsAsync()).Applied.Should().Be(2);
        (await RowsAsync(_a.AccountId)).Should().Equal(
            new Row("pm_one", "Active", false, 2031, _a.WorkspaceId), new Row("pm_two", "Removed", false, 2028, _a.WorkspaceId));
        (await RowsAsync(_b.AccountId)).Should().BeEmpty();

        // One entry per event that changed a card, by nobody: the late copy changed nothing.
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var audit = new NpgsqlCommand(
            "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = 'BillingPaymentMethodChanged' AND actor_user_id IS NULL",
            connection);
        audit.Parameters.AddWithValue("a", _a.AccountId);
        ((long)(await audit.ExecuteScalarAsync())!).Should().Be(3);
    }

    [Fact]
    public async Task ACardEventStoresNoPersonalData()
    {
        _provider.Cards.Add(Card("pm_one", "4821"));
        await DeliverAsync("evt_private", "payment_method.attached", Attached("pm_one"));

        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT raw_data::text FROM billing.billing_events WHERE provider_event_id = 'evt_private'", connection);
        ((string)(await command.ExecuteScalarAsync())!).Should().Contain(CustomerId).And.NotContain("lan@example.com");
    }

    [Fact]
    public async Task ACardTheProvidersEventStoredFirst_StillBecomesTheDefault_WhenThePersonReturns()
    {
        await AddThroughProviderAsync("evt_first", Card("pm_one", "4821"));

        var confirm = await SendAsync(_a.User, HttpMethod.Post, Url("/setups/confirm"), new { setupId = SetupId });

        confirm.Status.Should().Be(HttpStatusCode.OK, confirm.Body.ToString());
        (await RowsAsync(_a.AccountId)).Should().ContainSingle(r => r.IsDefault);
        _provider.CustomerDefault.Should().Be("pm_one");
    }

    [Fact]
    public async Task ASettledCheckout_BringsTheCardItUsed_AsTheDefault_AndAFailedReadNeverHoldsTheSubscriptionBack()
    {
        await SeedSubscriptionAsync(providerId: null);
        _provider.Cards.Add(Card("pm_checkout", "4242"));
        _provider.SubscriptionDefault = "pm_checkout";
        string Settled(string status) => $$"""
            {"id":"{{SubscriptionId}}","object":"subscription","customer":"{{CustomerId}}","status":"{{status}}","cancel_at_period_end":false,
             "default_payment_method":"pm_checkout","current_period_start":{{T0.ToUnixTimeSeconds()}},"current_period_end":{{T0.AddDays(30).ToUnixTimeSeconds()}} }
            """;

        _provider.Outage = (BillingProviderErrors.Unavailable, true);
        await DeliverAsync("evt_sub_1", "customer.subscription.updated", Settled("active"));
        (await ApplyEventsAsync()).Applied.Should().Be(1, "the subscription change stands without the card read");
        (await RowsAsync(_a.AccountId)).Should().BeEmpty();

        _provider.Outage = null;
        await DeliverAsync("evt_sub_2", "customer.subscription.updated", Settled("active"));
        await ApplyEventsAsync();
        (await RowsAsync(_a.AccountId)).Should().Equal(new Row("pm_checkout", "Active", true, 2028, _a.WorkspaceId));

        var reads = _provider.Reads;
        await DeliverAsync("evt_sub_3", "customer.subscription.updated", Settled("active"));
        await ApplyEventsAsync();
        _provider.Reads.Should().Be(reads, "a subscription event that names the known default asks nothing");
    }

    [Fact]
    public async Task AnOutageParksACardEvent_AndAnUnknownCustomerIsNeverAttached()
    {
        _provider.Cards.Add(Card("pm_one", "4821"));
        _provider.Outage = (BillingProviderErrors.Unavailable, true);
        await DeliverAsync("evt_parked", "payment_method.attached", Attached("pm_one"));
        await DeliverAsync("evt_stranger", "payment_method.attached", """{"id":"pm_x","object":"payment_method","customer":"cus_stranger"}""");

        (await ApplyEventsAsync()).Parked.Should().Be(2);
        (await RowsAsync(_a.AccountId)).Should().BeEmpty();
        (await RowsAsync(_b.AccountId)).Should().BeEmpty();
    }
}
