using MediatR;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.API;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Lifecycle;
using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Application.Features.Billing.Trials;
using Notrelix.Application.Features.Billing.Subscriptions.Queries.GetWorkspaceBillingSubscription;
using Notrelix.Application.Features.Billing.Trials.Commands.StartBillingTrial;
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
/// The subscription lifecycle on the real database roles. The worker login gives each active account one Free subscription (a
/// second and a concurrent pass add none), renews Free, expires a paid term nothing renews, ends a trial back on Free, and leaves
/// provider-owned rows alone. A trial starts through the owner-defined function on the application login, once per plan family;
/// the application login cannot write subscriptions and the function refuses another account's scope.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingLifecycleRealRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;

    public BillingLifecycleRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "billing-life-a@example.com", "LifeA", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "billing-life-b@example.com", "LifeB", "hash");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private sealed class MutableClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = now;
    }

    private sealed record Row(string Status, string Tier, Guid PlanId, DateTimeOffset Start, DateTimeOffset End, string[] Trialed, long Version);

    private WebApplicationFactory<Program> Host(MutableClock clock)
    {
        var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString, new Dictionary<string, string?>
        {
            [BillingLifecycleOptions.SectionName + ":Enabled"] = "false",
            [BillingEventProcessingOptions.SectionName + ":Enabled"] = "false",
        });
        return factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDateTimeProvider>();
            services.AddSingleton<IDateTimeProvider>(clock);
        }));
    }

    /// <summary>One pass of the worker, in a worker scope: the same call the hosted loop makes.</summary>
    private static async Task<BillingLifecycleRunSummary> PassAsync(WebApplicationFactory<Program> factory)
    {
        await using var scope = factory.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BillingLifecycleRunner>().RunOnceAsync(100, CancellationToken.None);
    }

    private static void EnterRequestOfAccount(IServiceScope scope, AppRoleTenant tenant) =>
        ((CurrentTenantContext)scope.ServiceProvider.GetRequiredService<ICurrentTenantContext>())
            .SetWorkspace(tenant.AccountId, tenant.WorkspaceId, tenant.User.Id);

    /// <summary>Starts a trial through the registered handler on the application login, as the account's Owner.</summary>
    private static async Task<Result<BillingTrialDto>> StartTrialAsync(WebApplicationFactory<Program> factory, AppRoleTenant tenant, string plan)
    {
        using var scope = factory.Services.CreateScope();
        EnterRequestOfAccount(scope, tenant);
        // The handler is registered (it resolves from the container). It is built here with the person of the request,
        // because the test has no sign-in cookie for the user id the real request context reads.
        scope.ServiceProvider.GetRequiredService<IRequestHandler<StartBillingTrialCommand, Result<BillingTrialDto>>>().Should().NotBeNull();
        var person = new Mock<ICurrentRequestContext>();
        person.Setup(c => c.UserId).Returns(tenant.User.Id);
        person.Setup(c => c.RequireAccountId()).Returns(tenant.AccountId);
        var handler = new StartBillingTrialCommandHandler(
            scope.ServiceProvider.GetRequiredService<BillingPlanCatalogReader>(),
            scope.ServiceProvider.GetRequiredService<IBillingTrialStore>(),
            person.Object,
            scope.ServiceProvider.GetRequiredService<IDateTimeProvider>());
        return await handler.Handle(new StartBillingTrialCommand(tenant.WorkspaceId, plan), CancellationToken.None);
    }

    private static async Task<BillingSubscriptionOverviewDto> OverviewAsync(WebApplicationFactory<Program> factory, AppRoleTenant tenant)
    {
        using var scope = factory.Services.CreateScope();
        EnterRequestOfAccount(scope, tenant);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await scope.ServiceProvider.GetRequiredService<IRlsSessionContext>().ApplyAsync(CancellationToken.None);
        var handler = scope.ServiceProvider.GetRequiredService<IRequestHandler<GetWorkspaceBillingSubscriptionQuery, Result<BillingSubscriptionOverviewDto>>>();
        var result = await handler.Handle(new GetWorkspaceBillingSubscriptionQuery(tenant.WorkspaceId), CancellationToken.None);
        await transaction.CommitAsync();
        result.Succeeded.Should().BeTrue();
        return result.Data!;
    }

    private async Task<Row[]> RowsAsync(Guid accountId)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT status, tier, plan_id, current_period_start, current_period_end, trialed_plan_families, version
              FROM billing.subscriptions WHERE account_id = @a AND workspace_id IS NULL ORDER BY created_at, id
            """,
            connection);
        command.Parameters.AddWithValue("a", accountId);
        var rows = new List<Row>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add(new Row(
                reader.GetString(0), reader.GetString(1), reader.GetGuid(2), reader.GetFieldValue<DateTimeOffset>(3),
                reader.GetFieldValue<DateTimeOffset>(4), reader.GetFieldValue<string[]>(5), reader.GetInt64(6)));
        return rows.ToArray();
    }

    private async Task SeedAsync(AppRoleTenant tenant, SubscriptionTier tier, Guid planId, DateTimeOffset start, DateTimeOffset end, string? providerId = null)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        var subscription = Subscription.Create(tenant.AccountId, planId, tier, start, end, null, start);
        if (providerId is not null) subscription.LinkProviderSubscription(providerId, null, start);
        owner.Subscriptions.Add(subscription);
        await owner.SaveChangesAsync();
    }

    private async Task<long> OwnerCountAsync(string sql, Guid accountId)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("a", accountId);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    [Fact]
    public async Task EveryActiveAccountGetsOneFreeSubscription_AndASecondOrConcurrentPassAddsNone()
    {
        var clock = new MutableClock(T0);
        using var factory = Host(clock);

        var first = await PassAsync(factory);
        first.Created.Should().BeGreaterThanOrEqualTo(2);
        foreach (var tenant in new[] { _a, _b })
        {
            var rows = await RowsAsync(tenant.AccountId);
            var row = rows.Should().ContainSingle().Subject;
            (row.Status, row.Tier, row.PlanId).Should().Be(("Active", "Free", PlanCatalogSeed.FreeId));
            (row.Start, row.End).Should().Be((T0, T0.AddMonths(1)));
        }

        var second = await Task.WhenAll(PassAsync(factory), PassAsync(factory));
        second.Sum(s => s.Created).Should().Be(0);
        (await RowsAsync(_a.AccountId)).Should().HaveCount(1);
    }

    [Fact]
    public async Task AFreeSubscriptionRenewsOnce_APaidTermNothingRenewsExpires_AndAProviderOwnedRowIsLeftAlone()
    {
        var clock = new MutableClock(T0);
        using var factory = Host(clock);
        await SeedAsync(_a, SubscriptionTier.Free, PlanCatalogSeed.FreeId, T0.AddMonths(-1), T0);
        await SeedAsync(_b, SubscriptionTier.Pro, PlanCatalogSeed.ProId, T0.AddMonths(-1), T0);
        clock.UtcNow = T0.AddHours(1);

        var pass = await PassAsync(factory);

        pass.Renewed.Should().Be(1);
        pass.Expired.Should().Be(1);
        var free = (await RowsAsync(_a.AccountId)).Single();
        (free.Status, free.Start, free.End).Should().Be(("Active", T0, T0.AddMonths(1)));
        (await RowsAsync(_b.AccountId)).Single().Status.Should().Be("Expired");
        (await OwnerCountAsync(
            "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = 'BillingSubscriptionChanged'", _b.AccountId))
            .Should().Be(1, "an expiry is audited on the account");

        var again = await PassAsync(factory);
        again.Renewed.Should().Be(0, "the renewed period has not ended");
        again.Expired.Should().Be(0, "an expired row is not due again");
        again.Created.Should().Be(1, "the account whose paid term ended is back on a Free subscription of its own");
        (await RowsAsync(_b.AccountId)).Select(r => (r.Status, r.Tier)).Should().Equal(("Expired", "Pro"), ("Active", "Free"));
        (await RowsAsync(_a.AccountId)).Single().Version.Should().Be(free.Version);

        // A provider-owned subscription past its end is the provider's to move.
        await using (var connection = new NpgsqlConnection(_fixture.OwnerConnectionString))
        {
            await connection.OpenAsync();
            await using var reset = new NpgsqlCommand(
                "UPDATE billing.subscriptions SET tier = 'Pro', plan_id = @p, provider_subscription_id = 'sub_life_1', current_period_end = @e WHERE account_id = @a AND status = 'Active'",
                connection);
            reset.Parameters.AddWithValue("p", PlanCatalogSeed.ProId);
            reset.Parameters.AddWithValue("e", T0);
            reset.Parameters.AddWithValue("a", _b.AccountId);
            await reset.ExecuteNonQueryAsync();
        }

        (await PassAsync(factory)).Total.Should().Be(0);
        (await RowsAsync(_b.AccountId)).Last().Status.Should().Be("Active");
    }

    [Fact]
    public async Task ATrialStartsOncePerPlanFamily_GivesThePlan_EndsBackOnFree_AndCannotBeTakenAgain()
    {
        var clock = new MutableClock(T0);
        using var factory = Host(clock);
        await PassAsync(factory);

        var started = await StartTrialAsync(factory, _a, "pro");
        started.Succeeded.Should().BeTrue();
        started.Data.Should().Be(new BillingTrialDto("pro", "Pro", T0.AddDays(14), false));
        var rows = await RowsAsync(_a.AccountId);
        var trial = rows.Should().ContainSingle("the Free row became the trial row").Subject;
        (trial.Status, trial.Tier, trial.PlanId, trial.End).Should().Be(("Trialing", "Pro", PlanCatalogSeed.ProId, T0.AddDays(14)));
        trial.Trialed.Should().Equal("pro");
        (await OwnerCountAsync(
            "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = 'BillingSubscriptionChanged'", _a.AccountId))
            .Should().Be(1);

        var overview = await OverviewAsync(factory, _a);
        (overview.PlanCode, overview.Status, overview.TrialEndsAt).Should().Be(("pro", "Trialing", T0.AddDays(14)));
        overview.NextChange.Should().Be(new BillingSubscriptionNextChangeDto("TrialEnds", T0.AddDays(14)));
        overview.TrialOffers.Should().BeEmpty();

        var repeat = await StartTrialAsync(factory, _a, "pro");
        repeat.Data!.AlreadyStarted.Should().BeTrue();
        (await RowsAsync(_a.AccountId)).Single().Version.Should().Be(trial.Version, "a repeat changes nothing");

        clock.UtcNow = T0.AddDays(14).AddMinutes(1);
        (await PassAsync(factory)).TrialsEnded.Should().Be(1);
        var ended = (await RowsAsync(_a.AccountId)).Single();
        (ended.Status, ended.Tier, ended.PlanId).Should().Be(("Active", "Free", PlanCatalogSeed.FreeId));
        ended.Trialed.Should().Equal("pro");
        (await PassAsync(factory)).Total.Should().Be(0, "the worker's second run is a no-op");
        (await OverviewAsync(factory, _a)).PlanCode.Should().Be("free");

        var second = await StartTrialAsync(factory, _a, "pro");
        second.Succeeded.Should().BeFalse();
        second.TypedErrors.Single().Code.Should().Be("billing.trial.already-used");
    }

    [Fact]
    public async Task ATrialCanStartBeforeTheWorkerCreatedTheFreeRow_AndAPaidAccountIsNotEligible()
    {
        var clock = new MutableClock(T0);
        using var factory = Host(clock);

        (await StartTrialAsync(factory, _a, "pro")).Succeeded.Should().BeTrue();
        (await RowsAsync(_a.AccountId)).Should().ContainSingle().Which.Status.Should().Be("Trialing");

        await SeedAsync(_b, SubscriptionTier.Pro, PlanCatalogSeed.ProId, T0.AddDays(-1), T0.AddYears(1));
        var paid = await StartTrialAsync(factory, _b, "pro");
        paid.Succeeded.Should().BeFalse();
        paid.TypedErrors.Single().Code.Should().Be("billing.trial.not-eligible");
        (await RowsAsync(_b.AccountId)).Single().Status.Should().Be("Active");
    }

    [Fact]
    public async Task TheApplicationLoginCannotWriteSubscriptions_AndTheTrialFunctionRefusesAnotherAccountsScope()
    {
        var clock = new MutableClock(T0);
        using var factory = Host(clock);
        await PassAsync(factory);

        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using (var write = new NpgsqlCommand("UPDATE billing.subscriptions SET status = 'Expired'", connection))
            await FluentActions.Awaiting(() => write.ExecuteNonQueryAsync()).Should().ThrowAsync<PostgresException>();

        // The function runs with the scope of account A but is asked to start account B's trial.
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var scope = new NpgsqlCommand(
            """
            SELECT set_config('app.request_scope', 'app', true), set_config('app.current_account_id', @a::text, true),
                   set_config('app.current_user_id', @u::text, true), set_config('app.current_workspace_id', @w::text, true)
            """, connection, transaction))
        {
            scope.Parameters.AddWithValue("a", _a.AccountId);
            scope.Parameters.AddWithValue("u", _a.User.Id);
            scope.Parameters.AddWithValue("w", _a.WorkspaceId);
            await scope.ExecuteNonQueryAsync();
        }

        await using var call = new NpgsqlCommand(
            "SELECT * FROM ops.start_billing_trial(@acc, @ws, @u, @plan, 'pro', 14, @at)", connection, transaction);
        call.Parameters.AddWithValue("acc", _b.AccountId);
        call.Parameters.AddWithValue("ws", _b.WorkspaceId);
        call.Parameters.AddWithValue("u", _a.User.Id);
        call.Parameters.AddWithValue("plan", PlanCatalogSeed.ProId);
        call.Parameters.AddWithValue("at", T0);
        var error = await FluentActions.Awaiting(() => call.ExecuteReaderAsync()).Should().ThrowAsync<PostgresException>();
        error.Which.SqlState.Should().Be("42501");
    }
}
