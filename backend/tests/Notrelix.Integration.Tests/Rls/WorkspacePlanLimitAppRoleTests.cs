using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.API;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Infrastructure.Billing;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The workspace cap of the plan on the application-role login through the production host (real PostgreSQL, row-level
/// security on, real pipeline). An account with no subscription is on Free and holds one workspace; the next create is a 422
/// with the plan-limit code and writes nothing. Pro holds five and then refuses; Enterprise has no cap; a deleted workspace
/// frees its place; another account's workspaces never count; Billing that cannot answer is a 503 and writes nothing.
/// A database seeded before the cap gets the limit added to the baseline plans, and only where it is absent. Needs Docker.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class WorkspacePlanLimitAppRoleTests : IAsyncLifetime
{
    private const string PlanLimitCode = "workspaces.workspace.plan-limit";

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private WebApplicationFactory<Program>? _factory;

    public WorkspacePlanLimitAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-plan-cap@example.com", "Apc", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-plan-cap@example.com", "Bpc", "hash");
        await MakeAccountOwnerAsync(_a);
        await MakeAccountOwnerAsync(_b);
    }

    // The seeded tenant owns a workspace only; creating one needs the account-level Owner membership and its grant.
    private async Task MakeAccountOwnerAsync(AppRoleTenant tenant)
    {
        var now = DateTimeOffset.UtcNow;
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.AccountMembers.Add(AccountMember.Create(tenant.AccountId, tenant.User.Id, AccountRole.Owner, tenant.User.Id, now));
        ctx.AccessGrants.Add(new AccessGrant(
            accountId: tenant.AccountId, workspaceId: null, userId: tenant.User.Id, sourceContext: "Account",
            membershipStatus: "Active", roleCodes: ["Owner"], permissionCodes: [], isAccountAdmin: true,
            isWorkspaceAdmin: false, grantedAt: now));
        await ctx.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    private async Task<HttpResponseMessage> CreateAsync(AppRoleTenant who, string name, WebApplicationFactory<Program>? factory = null)
    {
        factory ??= Factory;
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        client.DefaultRequestHeaders.Authorization = new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who.User));
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/accounts/{who.AccountId}/workspaces")
        {
            Content = JsonContent.Create(new { name, isPersonal = false }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request);
    }

    private async Task<string?> ErrorCodeAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("errorCode", out var code) ? code.GetString() : null;
    }

    private async Task SubscribeAsync(AppRoleTenant tenant, SubscriptionTier tier, Guid planId)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        var now = DateTimeOffset.UtcNow;
        owner.Subscriptions.Add(Subscription.Create(tenant.AccountId, planId, tier, now.AddDays(-1), now.AddDays(30), null, now));
        await owner.SaveChangesAsync();
    }

    private async Task<long> OwnerCountAsync(string sql, params (string Name, object Value)[] args)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in args) command.Parameters.AddWithValue(name, value);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private Task<long> WorkspacesOfAsync(AppRoleTenant tenant) =>
        OwnerCountAsync("SELECT count(*) FROM workspace.workspaces WHERE account_id = @a", ("a", tenant.AccountId));

    [Fact]
    public async Task AFreeAccountAtItsOneWorkspace_IsRefusedWithThePlanLimitCode_AndWritesNothing()
    {
        using var response = await CreateAsync(_a, "Second");

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, await response.Content.ReadAsStringAsync());
        (await ErrorCodeAsync(response)).Should().Be(PlanLimitCode);
        (await WorkspacesOfAsync(_a)).Should().Be(1);
    }

    [Fact]
    public async Task AProAccount_HoldsFiveWorkspaces_AndTheSixthIsRefused()
    {
        await SubscribeAsync(_a, SubscriptionTier.Pro, PlanCatalogSeed.ProId);

        for (var i = 2; i <= 5; i++)
        {
            using var ok = await CreateAsync(_a, $"Pro {i}");
            ok.StatusCode.Should().Be(HttpStatusCode.Created, await ok.Content.ReadAsStringAsync());
        }

        using var refused = await CreateAsync(_a, "Pro 6");
        refused.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ErrorCodeAsync(refused)).Should().Be(PlanLimitCode);
        (await WorkspacesOfAsync(_a)).Should().Be(5);
    }

    [Fact]
    public async Task AnEnterpriseAccount_HasNoCap()
    {
        await SubscribeAsync(_a, SubscriptionTier.Enterprise, PlanCatalogSeed.EnterpriseId);

        for (var i = 0; i < 7; i++)
        {
            using var ok = await CreateAsync(_a, $"Ent {i}");
            ok.StatusCode.Should().Be(HttpStatusCode.Created, await ok.Content.ReadAsStringAsync());
        }

        (await WorkspacesOfAsync(_a)).Should().Be(8);
    }

    [Fact]
    public async Task AnotherAccountsWorkspaces_DoNotCount_AndADeletedWorkspaceFreesItsPlace()
    {
        // Account B holds a workspace too; account A still has its own place only after A's workspace is deleted.
        (await OwnerCountAsync("SELECT count(*) FROM workspace.workspaces WHERE account_id = @a", ("a", _b.AccountId))).Should().Be(1);

        using var full = await CreateAsync(_a, "Blocked");
        full.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        await OwnerCountAsync(
            "WITH d AS (UPDATE workspace.workspaces SET deleted_at = now() WHERE id = @w RETURNING 1) SELECT count(*) FROM d", ("w", _a.WorkspaceId));

        using var free = await CreateAsync(_a, "Fresh start");
        free.StatusCode.Should().Be(HttpStatusCode.Created, await free.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task BillingThatCannotAnswer_RefusesWith503_AndWritesNothing()
    {
        await SubscribeAsync(_a, SubscriptionTier.Enterprise, PlanCatalogSeed.EnterpriseId);
        using var broken = Factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.RemoveAll<IBillingCapabilityFacts>();
            s.AddScoped<IBillingCapabilityFacts, ThrowingFacts>();
        }));

        using var response = await CreateAsync(_a, "Nope", broken);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable, await response.Content.ReadAsStringAsync());
        (await ErrorCodeAsync(response)).Should().Be("billing.unavailable");
        response.Headers.RetryAfter.Should().NotBeNull();
        (await WorkspacesOfAsync(_a)).Should().Be(1);
    }

    [Fact]
    public async Task TheSeedAddsTheLimitToBaselinePlansThatLackIt_AndNeverChangesOneThatExists()
    {
        await OwnerCountAsync(
            "WITH d AS (DELETE FROM billing.plan_limits WHERE feature_code IN ('WORKSPACE_COUNT', 'CONNECTION_COUNT') RETURNING 1) SELECT count(*) FROM d");
        await OwnerCountAsync(
            "WITH u AS (UPDATE billing.plan_limits SET limit_value = 9 WHERE feature_code = 'MEMBER_SEAT' AND plan_id = @p RETURNING 1) SELECT count(*) FROM u",
            ("p", PlanCatalogSeed.FreeId));

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using (var owner = _fixture.CreateOwnerContext(system))
            await PlanCatalogSeed.EnsureAsync(owner);
        await using (var owner = _fixture.CreateOwnerContext(system))
            await PlanCatalogSeed.EnsureAsync(owner);

        async Task<string> Row(Guid plan) => (await OwnerCountAsync(
            "SELECT CASE WHEN is_unlimited THEN -1 ELSE limit_value END FROM billing.plan_limits WHERE feature_code = 'WORKSPACE_COUNT' AND plan_id = @p", ("p", plan))).ToString();

        (await Row(PlanCatalogSeed.FreeId)).Should().Be("1");
        (await Row(PlanCatalogSeed.ProId)).Should().Be("5");
        (await Row(PlanCatalogSeed.EnterpriseId)).Should().Be("-1");
        (await OwnerCountAsync("SELECT count(*) FROM billing.plan_limits WHERE feature_code = 'WORKSPACE_COUNT'")).Should().Be(3);
        (await OwnerCountAsync("SELECT count(*) FROM billing.plan_limits WHERE feature_code = 'CONNECTION_COUNT'")).Should().Be(3);
        (await OwnerCountAsync(
            "SELECT limit_value FROM billing.plan_limits WHERE feature_code = 'CONNECTION_COUNT' AND plan_id = @p", ("p", PlanCatalogSeed.FreeId))).Should().Be(3);
        (await OwnerCountAsync(
            "SELECT limit_value FROM billing.plan_limits WHERE feature_code = 'MEMBER_SEAT' AND plan_id = @p", ("p", PlanCatalogSeed.FreeId))).Should().Be(9);
    }

    private sealed class ThrowingFacts : IBillingCapabilityFacts
    {
        public Task<BillingCapabilityFact?> GetCapabilityAsync(Guid accountId, Guid workspaceId, string capabilityCode, int requestedAmount, CancellationToken cancellationToken)
            => throw new InvalidOperationException("Billing is down.");
    }
}
