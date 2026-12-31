using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.API;
using Notrelix.Application.Features.Billing.Events;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Application.Features.Billing.Subscriptions;
using Notrelix.Domain.Billing.Customers;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Billing;
using Notrelix.Infrastructure.Data;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// Reconciliation on the real database roles: the worker login reads the paying accounts, stores what the provider says as a
/// receipt, and the event processor applies it. The provider is a fake.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingReconciliationRealRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private const string CustomerId = "cus_rec_1";

    private readonly AppRoleTestContainer _fixture;
    private readonly FakeProvider _provider = new();
    private AppRoleTenant _a = null!;

    public BillingReconciliationRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "billing-rec-a@example.com", "RecA", "hash");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private sealed class Clock : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = T0.AddDays(2);
    }

    private sealed class FakeProvider : IBillingSubscriptionProvider
    {
        public bool CanSell(string planFamily) => true;

        public Task<BillingProviderResult<ProviderScheduledChange>> SchedulePlanChangeAsync(SchedulePlanChange request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<BillingProviderResult<ProviderScheduleReleased>> ReleaseScheduleAsync(string providerScheduleId, CancellationToken ct) =>
            throw new NotSupportedException();

        public string[] Held { get; set; } = [];

        public Task<BillingProviderResult<ProviderSubscriptions>> ListSubscriptionsAsync(string providerCustomerId, CancellationToken cancellationToken) =>
            Task.FromResult(BillingProviderResult<ProviderSubscriptions>.Success(
                new ProviderSubscriptions(providerCustomerId == CustomerId ? Held : [])));

        public Task<BillingProviderResult<ProviderSubscriptionTerms>> SetCancelAtPeriodEndAsync(
            SetProviderCancellation request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<BillingProviderResult<ProviderSubscriptionQuantity>> SetQuantityAsync(
            string providerSubscriptionId, int quantity, CancellationToken cancellationToken, string? providerScheduleId = null) => throw new NotSupportedException();
    }

    private WebApplicationFactory<Program> Host(Clock clock) =>
        AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString, new Dictionary<string, string?>
        {
            [BillingEventProcessingOptions.SectionName + ":Enabled"] = "false",
            [BillingLifecycleOptions.SectionName + ":Enabled"] = "false",
            ["Billing:Stripe:Prices:pro"] = "price_pro_test",
        }).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDateTimeProvider>();
            services.AddSingleton<IDateTimeProvider>(clock);
            services.RemoveAll<IBillingSubscriptionProvider>();
            services.AddSingleton<IBillingSubscriptionProvider>(_provider);
        }));

    private static async Task<int> ReconcileAsync(WebApplicationFactory<Program> factory)
    {
        await using var scope = factory.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BillingReconciliationRunner>().RunOnceAsync(100, CancellationToken.None);
    }

    private static async Task<BillingEventRunSummary> ApplyAsync(WebApplicationFactory<Program> factory)
    {
        await using var scope = factory.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BillingEventRunner>().RunOnceAsync(100, CancellationToken.None);
    }

    private static string Held(string status) => $$$"""
        {"object":"subscription","id":"sub_rec_1","customer":"{{{CustomerId}}}","status":"{{{status}}}","cancel_at_period_end":false,
         "items":{"data":[{"quantity":1,"price":{"id":"price_pro_test"},
           "current_period_start":{{{T0.ToUnixTimeSeconds()}}},"current_period_end":{{{T0.AddDays(30).ToUnixTimeSeconds()}}}}]}}
        """;

    private async Task SeedAsync(Guid planId, SubscriptionTier tier, string? providerSubscriptionId)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        var subscription = Subscription.Create(
            _a.AccountId, planId, tier, T0.AddDays(-5), T0.AddDays(25), _a.User.Id, T0.AddDays(-5));
        if (providerSubscriptionId is not null)
            subscription.LinkProviderSubscription(providerSubscriptionId, null, T0.AddDays(-5));
        owner.BillingCustomers.Add(BillingCustomer.Create(_a.AccountId, CustomerId, null, T0.AddDays(-5)));
        owner.Subscriptions.Add(subscription);
        await owner.SaveChangesAsync();
    }

    private async Task<string> RowAsync()
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT status || ' ' || tier || ' ' || COALESCE(provider_subscription_id, '-')
              FROM billing.subscriptions WHERE account_id = @a AND workspace_id IS NULL
            """,
            connection);
        command.Parameters.AddWithValue("a", _a.AccountId);
        return (string)(await command.ExecuteScalarAsync())!;
    }

    [Fact]
    public async Task ALostCheckout_IsFound_AndTheAccountIsOnProAfterOneEventPass()
    {
        var clock = new Clock();
        using var factory = Host(clock);
        await SeedAsync(PlanCatalogSeed.FreeId, SubscriptionTier.Free, null);
        _provider.Held = [Held("active")];

        (await ReconcileAsync(factory)).Should().Be(1);
        (await ReconcileAsync(factory)).Should().Be(0, "the first difference still waits to be applied");
        (await ApplyAsync(factory)).Applied.Should().Be(1);

        (await RowAsync()).Should().Be("Active Pro sub_rec_1");
        clock.UtcNow = clock.UtcNow.AddHours(6);
        (await ReconcileAsync(factory)).Should().Be(0, "the row now says what the provider says");
    }

    [Fact]
    public async Task ALostCancellation_EndsTheSubscription()
    {
        var clock = new Clock();
        using var factory = Host(clock);
        await SeedAsync(PlanCatalogSeed.ProId, SubscriptionTier.Pro, "sub_rec_1");
        _provider.Held = [Held("canceled")];

        (await ReconcileAsync(factory)).Should().Be(1);
        (await ApplyAsync(factory)).Applied.Should().Be(1);

        (await RowAsync()).Should().Be("Canceled Pro sub_rec_1");
        (await ReconcileAsync(factory)).Should().Be(0, "an ended row is not read again");
    }
}
