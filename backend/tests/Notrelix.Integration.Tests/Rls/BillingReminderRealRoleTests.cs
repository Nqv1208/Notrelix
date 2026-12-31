using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.API;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Billing;
using Notrelix.Infrastructure.Data;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>Overdue and trial-ending emails under the worker login: the right people, once per step.</summary>
[Collection("DatabaseAppRole")]
public sealed class BillingReminderRealRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    private readonly AppRoleTestContainer _fixture;
    private readonly MutableClock _clock = new(T0);
    private WebApplicationFactory<Program> _host = null!;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;

    public BillingReminderRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "billing-remind-a@example.com", "RemindA", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "billing-remind-b@example.com", "RemindB", "hash");
        foreach (var tenant in new[] { _a, _b })
            await AddAccountOwnerAsync(tenant, tenant.User.Id);
        _host = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString, new Dictionary<string, string?>
        {
            [BillingLifecycleOptions.SectionName + ":Enabled"] = "false",
            [BillingEventProcessingOptions.SectionName + ":Enabled"] = "false",
            [PaymentMethodNoticeOptions.SectionName + ":Enabled"] = "false",
        }).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDateTimeProvider>();
            services.AddSingleton<IDateTimeProvider>(_clock);
        }));
        _ = _host.Services; // the host start seeds the plan catalog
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

    private async Task SeedAsync(Subscription subscription)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        owner.Subscriptions.Add(subscription);
        await owner.SaveChangesAsync();
    }

    private async Task AddAccountOwnerAsync(AppRoleTenant tenant, Guid userId)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        owner.AccountMembers.Add(AccountMember.Create(tenant.AccountId, userId, AccountRole.Owner, tenant.User.Id, T0));
        await owner.SaveChangesAsync();
    }

    private async Task<int> RunAsync()
    {
        await using var scope = _host.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BillingReminderRunner>().RunOnceAsync(100, CancellationToken.None);
    }

    private async Task<long> EmailsAsync(string template, Guid workspaceId)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM notifications.email_outbox WHERE starts_with(deduplication_key, @t) AND workspace_id = @w", connection);
        command.Parameters.AddWithValue("t", template);
        command.Parameters.AddWithValue("w", workspaceId);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> NoticesAsync(string type)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM notifications.notification_items i JOIN notifications.notification_recipients r ON r.notification_id = i.id " +
            "WHERE i.notification_type = @t AND i.workspace_id = @w AND r.recipient_user_id = @u", connection);
        command.Parameters.AddWithValue("t", type);
        command.Parameters.AddWithValue("w", _a.WorkspaceId);
        command.Parameters.AddWithValue("u", _a.User.Id);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    [Fact]
    public async Task AnOverduePayment_IsTold_OnDay0_3_And7_AndNoMore()
    {
        var subscription = Subscription.Create(
            _a.AccountId, PlanCatalogSeed.ProId, SubscriptionTier.Pro, T0.AddDays(-30), T0.AddDays(1), _a.User.Id, T0.AddDays(-30));
        subscription.ApplyProviderState(SubscriptionStatus.PastDue, null, false, null, T0);
        await SeedAsync(subscription);

        foreach (var (day, total) in new[] { (0, 1), (1, 1), (3, 2), (7, 3), (20, 3) })
        {
            _clock.UtcNow = T0.AddDays(day).AddMinutes(1);
            await RunAsync();
            (await RunAsync()).Should().Be(0, "each step is sent once");
            (await EmailsAsync("billing.overdue:", _a.WorkspaceId)).Should().Be(total, $"day {day}");
            (await NoticesAsync("billing.payment.overdue")).Should().Be(total, $"the Inbox is told with the email, day {day}");
        }

        (await EmailsAsync("billing.overdue:", _b.WorkspaceId)).Should().Be(0);
    }

    [Fact]
    public async Task AnAccountOwner_WhoIsInNoWorkspace_IsStillTold()
    {
        var outsider = await AppRoleUsers.AddAsync(_fixture, "billing-remind-outsider@example.com", "Outsider", "hash");
        await AddAccountOwnerAsync(_a, outsider.Id);
        var subscription = Subscription.Create(
            _a.AccountId, PlanCatalogSeed.ProId, SubscriptionTier.Pro, T0.AddDays(-30), T0.AddDays(1), _a.User.Id, T0.AddDays(-30));
        subscription.ApplyProviderState(SubscriptionStatus.PastDue, null, false, null, T0);
        await SeedAsync(subscription);

        _clock.UtcNow = T0.AddMinutes(1);
        await RunAsync();

        (await EmailsAsync("billing.overdue:", _a.WorkspaceId)).Should().Be(2);
    }

    [Fact]
    public async Task ATrial_IsTold_Once_ThreeDaysBeforeItEnds()
    {
        await SeedAsync(Subscription.Create(
            _a.AccountId, PlanCatalogSeed.ProId, SubscriptionTier.Pro, T0, T0.AddDays(14), _a.User.Id, T0));
        // A trial is started by a database function; the row it leaves is what matters here.
        await using (var connection = new NpgsqlConnection(_fixture.OwnerConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("UPDATE billing.subscriptions SET status = 'Trialing' WHERE account_id = @a", connection);
            command.Parameters.AddWithValue("a", _a.AccountId);
            (await command.ExecuteNonQueryAsync()).Should().Be(1);
        }

        _clock.UtcNow = T0.AddDays(10);
        (await RunAsync()).Should().Be(0, "four days are left");
        _clock.UtcNow = T0.AddDays(11).AddMinutes(1);
        (await RunAsync()).Should().Be(1);
        (await RunAsync()).Should().Be(0);
        (await EmailsAsync("billing.trial-ending:", _a.WorkspaceId)).Should().Be(1);
        (await NoticesAsync("billing.trial.ending")).Should().Be(1);
    }
}
