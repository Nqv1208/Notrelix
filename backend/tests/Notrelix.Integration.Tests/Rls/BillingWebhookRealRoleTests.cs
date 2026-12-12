using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Mvc.Testing;
using Notrelix.API;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Infrastructure.Identity.Services;
using Notrelix.Integration.Tests.Containers;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The payment provider paths on the real application login, the one the serving process runs as. A signed delivery is stored
/// through the owner-defined ops.record_billing_webhook_receipt function (no application-role write exists on billing_events),
/// a replay or a concurrent double delivery stores one receipt, an unknown event type is kept and ignored, and the provider
/// customer for an account is created once with only its reference stored, through the owner-defined customer functions. The
/// provider is a fake; no call reaches Stripe, and the signing secret is a fake.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingWebhookRealRoleTests : IAsyncLifetime
{
    private const string Route = "/api/v1/billing/webhooks/stripe";
    private const string Secret = "whsec_test_fake";
    private const string ProviderCustomerId = "cus_test_fake_1";

    private readonly AppRoleTestContainer _fixture;

    public BillingWebhookRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync() => await _fixture.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private sealed class CountingProvider : IBillingProvider
    {
        private int _calls;
        public int Calls => _calls;
        public bool Fail { get; set; }

        public Task<BillingProviderResult<ProviderCustomer>> CreateCustomerAsync(CreateProviderCustomer request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return Task.FromResult(Fail
                ? BillingProviderResult<ProviderCustomer>.Failure(BillingProviderErrors.Unavailable, retryable: true)
                : BillingProviderResult<ProviderCustomer>.Success(new ProviderCustomer(ProviderCustomerId)));
        }

        public Task<BillingProviderResult<ProviderHostedSession>> CreateCheckoutSessionAsync(CreateProviderCheckout request, CancellationToken cancellationToken) =>
            throw new NotSupportedException("The webhook suite makes no checkout.");

        public Task<BillingProviderResult<ProviderHostedSession>> CreatePortalSessionAsync(CreateProviderPortal request, CancellationToken cancellationToken) =>
            throw new NotSupportedException("The webhook suite opens no portal.");
    }

    private WebApplicationFactory<Program> Host(CountingProvider? provider = null)
    {
        var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString, new Dictionary<string, string?>
        {
            ["Billing:Stripe:WebhookSecret"] = Secret,
        });
        return provider is null ? factory : factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IBillingProvider>();
            services.AddSingleton<IBillingProvider>(provider);
        }));
    }

    private static string Body(string eventId, string type = "invoice.paid") =>
        $"{{\"id\":\"{eventId}\",\"type\":\"{type}\",\"created\":1799683190,\"data\":{{\"object\":{{\"id\":\"in_real_1\"}}}}}}";

    private static async Task<HttpResponseMessage> DeliverAsync(HttpClient client, string body)
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signature = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}")));
        using var request = new HttpRequestMessage(HttpMethod.Post, Route) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Add("Stripe-Signature", $"t={timestamp},v1={signature}");
        return await client.SendAsync(request);
    }

    private async Task<long> ReceiptCountAsync(string eventId)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT count(*) FROM billing.billing_events WHERE provider_event_id = @id", connection);
        command.Parameters.AddWithValue("id", eventId);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<(string Status, string Type)> ReceiptAsync(string eventId)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT status, type FROM billing.billing_events WHERE provider_event_id = @id", connection);
        command.Parameters.AddWithValue("id", eventId);
        await using var reader = await command.ExecuteReaderAsync();
        (await reader.ReadAsync()).Should().BeTrue();
        return (reader.GetString(0), reader.GetString(1));
    }

    [Fact]
    public async Task ASignedDelivery_IsStoredThroughTheBoundedFunction_AndAReplayChangesNothing()
    {
        using var factory = Host();
        using var client = factory.CreateClient();
        var body = Body("evt_real_replay");

        (await DeliverAsync(client, body)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await DeliverAsync(client, body)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await ReceiptCountAsync("evt_real_replay")).Should().Be(1, "the provider event id is unique");
        (await ReceiptAsync("evt_real_replay")).Status.Should().Be("Received", "a known event waits for the state step");
    }

    [Fact]
    public async Task ConcurrentDoubleDelivery_StoresOneReceipt_AndBothAreAnswered()
    {
        using var factory = Host();
        using var client = factory.CreateClient();
        var body = Body("evt_real_race");

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => DeliverAsync(client, body)));

        responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.OK);
        (await ReceiptCountAsync("evt_real_race")).Should().Be(1, "a concurrent duplicate fails the unique index and changes nothing");
    }

    [Fact]
    public async Task AnUnknownEventType_IsKeptAsUnmapped_AndIgnored_AndAnsweredOk()
    {
        using var factory = Host();
        using var client = factory.CreateClient();

        (await DeliverAsync(client, Body("evt_real_unknown", "customer.created"))).StatusCode.Should().Be(HttpStatusCode.OK);

        var receipt = await ReceiptAsync("evt_real_unknown");
        receipt.Status.Should().Be("Ignored");
        receipt.Type.Should().Be("Unmapped");
    }

    [Fact]
    public async Task ProvisioningAnAccount_CreatesTheProviderCustomerOnce_AndStoresOnlyItsReference()
    {
        var tenant = await AppRoleTenants.SeedAsync(_fixture, "billing-once@example.com", "BillingOnce", "hash");
        var provider = new CountingProvider();
        using var factory = Host(provider);
        using var scope = factory.Services.CreateScope();
        EnterRequestOfAccount(scope, tenant);
        var provisioning = scope.ServiceProvider.GetRequiredService<IBillingCustomerProvisioning>();

        var first = await provisioning.EnsureAsync(tenant.AccountId, CancellationToken.None);
        var second = await provisioning.EnsureAsync(tenant.AccountId, CancellationToken.None);

        first.ProviderCustomerId.Should().Be(ProviderCustomerId);
        second.Should().Be(first);
        provider.Calls.Should().Be(1, "the stored reference answers the second call without a provider call");
        (await CustomerRowsAsync(tenant.AccountId)).Should().Be(1);
        (await AuditRowsAsync(tenant.AccountId)).Should().Be(1, "the creation is audited once on the account");
    }

    [Fact]
    public async Task ConcurrentProvisioning_OfOneAccount_LeavesOneCustomer()
    {
        var tenant = await AppRoleTenants.SeedAsync(_fixture, "billing-race@example.com", "BillingRace", "hash");
        var provider = new CountingProvider();
        using var factory = Host(provider);

        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(async _ =>
        {
            using var scope = factory.Services.CreateScope();
            EnterRequestOfAccount(scope, tenant);
            return await scope.ServiceProvider.GetRequiredService<IBillingCustomerProvisioning>()
                .EnsureAsync(tenant.AccountId, CancellationToken.None);
        }));

        results.Select(r => r.ProviderCustomerId).Distinct().Should().ContainSingle().Which.Should().Be(ProviderCustomerId);
        (await CustomerRowsAsync(tenant.AccountId)).Should().Be(1, "the unique account index holds even under a race");
    }

    [Fact]
    public async Task AFailedProviderCall_StoresNothing_AndFailsTheCaller()
    {
        var tenant = await AppRoleTenants.SeedAsync(_fixture, "billing-fail@example.com", "BillingFail", "hash");
        var provider = new CountingProvider { Fail = true };
        using var factory = Host(provider);
        using var scope = factory.Services.CreateScope();
        EnterRequestOfAccount(scope, tenant);

        var act = () => scope.ServiceProvider.GetRequiredService<IBillingCustomerProvisioning>()
            .EnsureAsync(tenant.AccountId, CancellationToken.None);

        var thrown = await act.Should().ThrowAsync<BillingProviderException>();
        thrown.Which.Retryable.Should().BeTrue();
        (await CustomerRowsAsync(tenant.AccountId)).Should().Be(0);
    }

    /// <summary>
    /// Makes the scope the request of the account being provisioned: the store applies that request's session context, and
    /// the database accepts only the account the request names.
    /// </summary>
    private static void EnterRequestOfAccount(IServiceScope scope, AppRoleTenant tenant) =>
        ((CurrentTenantContext)scope.ServiceProvider.GetRequiredService<ICurrentTenantContext>())
            .SetAccount(tenant.AccountId, tenant.User.Id);

    private async Task<long> CustomerRowsAsync(Guid accountId)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT count(*) FROM billing.billing_customers WHERE account_id = @a", connection);
        command.Parameters.AddWithValue("a", accountId);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> AuditRowsAsync(Guid accountId)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = 'BillingCustomerCreated'", connection);
        command.Parameters.AddWithValue("a", accountId);
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
