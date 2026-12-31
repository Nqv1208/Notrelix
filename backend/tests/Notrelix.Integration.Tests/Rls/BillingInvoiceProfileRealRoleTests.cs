using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.API;
using Notrelix.Application.Features.Billing.InvoiceProfiles;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Domain.Billing.Customers;
using Notrelix.Domain.Identity.Users;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Data;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The invoice details end to end inside the server: saved over HTTP on the application login, sent to the provider on the
/// worker login. The provider is a fake; no call reaches Stripe.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingInvoiceProfileRealRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private readonly FakeDetails _provider = new();
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private WebApplicationFactory<Program> _factory = null!;

    public BillingInvoiceProfileRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "profile-a@example.com", "ProfileA", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "profile-b@example.com", "ProfileB", "hash");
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
            services.RemoveAll<IBillingCustomerDetailsProvider>();
            services.AddSingleton<IBillingCustomerDetailsProvider>(_provider);
        }));
        _ = _factory.Services;
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private sealed class FakeDetails : IBillingCustomerDetailsProvider
    {
        public List<UpdateProviderCustomerDetails> Sent { get; } = [];

        public Task<BillingProviderResult<ProviderCustomer>> UpdateCustomerDetailsAsync(
            UpdateProviderCustomerDetails request, CancellationToken cancellationToken)
        {
            Sent.Add(request);
            return Task.FromResult(BillingProviderResult<ProviderCustomer>.Success(new ProviderCustomer(request.ProviderCustomerId)));
        }
    }

    private static object Body(string taxId, long version) => new
    {
        company = " Acme ",
        taxId,
        addressLine = "1 Road",
        city = "Hanoi",
        country = "vn",
        billingEmail = "bill@acme.test",
        expectedVersion = version,
    };

    private async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(
        User who, Guid workspaceId, HttpMethod method, object? body = null)
    {
        string token;
        using (var scope = _factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var request = new HttpRequestMessage(method, $"/api/v1/workspaces/{workspaceId}/billing/invoice-profile");
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text).RootElement);
    }

    private async Task<int> SendUnsentAsync()
    {
        await using var scope = _factory.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<InvoiceProfileSyncRunner>().RunOnceAsync(100, CancellationToken.None);
    }

    private async Task<long> OwnerCountAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("a", _a.AccountId);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task TheOwnerSaves_TheWorkerSendsEachVersionOnce_AndAStaleChangeIsRefused()
    {
        var saved = await SendAsync(_a.User, _a.WorkspaceId, HttpMethod.Put, Body("0101", 0));
        saved.Status.Should().Be(HttpStatusCode.NoContent, saved.Body.ToString());
        (await SendUnsentAsync()).Should().Be(0, "no provider customer exists yet");

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using (var owner = _fixture.CreateOwnerContext(system))
        {
            owner.BillingCustomers.Add(BillingCustomer.Create(_a.AccountId, "cus_profile_1", null, DateTimeOffset.UtcNow));
            await owner.SaveChangesAsync();
        }

        (await SendUnsentAsync()).Should().Be(1);
        (await SendUnsentAsync()).Should().Be(0);
        _provider.Sent.Single().Fields.Should().Be(
            new InvoiceProfileFields("Acme", "0101", "1 Road", "Hanoi", "VN", "bill@acme.test"));

        (await SendAsync(_a.User, _a.WorkspaceId, HttpMethod.Put, Body("0101", 0))).Status
            .Should().Be(HttpStatusCode.NoContent, "the same values change nothing");
        var stale = await SendAsync(_a.User, _a.WorkspaceId, HttpMethod.Put, Body("0202", 0));
        stale.Status.Should().Be(HttpStatusCode.Conflict, stale.Body.ToString());
        (await SendAsync(_a.User, _a.WorkspaceId, HttpMethod.Put, Body("0202", 1))).Status.Should().Be(HttpStatusCode.NoContent);
        (await SendUnsentAsync()).Should().Be(1);
        _provider.Sent[^1].Fields.TaxId.Should().Be("0202");

        var read = await SendAsync(_a.User, _a.WorkspaceId, HttpMethod.Get);
        read.Body.GetProperty("version").GetInt64().Should().Be(2);
        read.Body.GetProperty("canManage").GetBoolean().Should().BeTrue();
        (await OwnerCountAsync(
            "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = 'BillingInvoiceProfileChanged'"))
            .Should().Be(2);
    }

    [Fact]
    public async Task AnotherAccount_NeitherReadsNorWritesIt_AndTheApplicationLoginCannotWriteTheTable()
    {
        (await SendAsync(_a.User, _a.WorkspaceId, HttpMethod.Put, Body("0101", 0))).Status.Should().Be(HttpStatusCode.NoContent);

        (await SendAsync(_b.User, _a.WorkspaceId, HttpMethod.Get)).Status.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(_b.User, _a.WorkspaceId, HttpMethod.Put, Body("0303", 1))).Status.Should().Be(HttpStatusCode.NotFound);
        var own = await SendAsync(_b.User, _b.WorkspaceId, HttpMethod.Get);
        own.Body.GetProperty("version").GetInt64().Should().Be(0);

        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("UPDATE billing.invoice_profiles SET company = 'x'", connection);
        (await command.Invoking(c => c.ExecuteNonQueryAsync()).Should().ThrowAsync<PostgresException>())
            .Which.SqlState.Should().Be("42501");
    }
}
