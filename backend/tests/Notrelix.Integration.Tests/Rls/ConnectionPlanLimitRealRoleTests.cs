using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Infrastructure.Data.Migrations;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The plan's connection limit over HTTP on the application role. A workspace of a Free account holds three connections.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class ConnectionPlanLimitRealRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program> _host = null!;
    private AppRoleTenant _a = null!;

    public ConnectionPlanLimitRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "connection-limit@example.com", "Connections", "hash");
        _host = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
    }

    public Task DisposeAsync()
    {
        _host.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task TwoConnectsAtOnce_NeverBothTakeTheLastSlot_AndTheRefusalNamesThePlanLimit()
    {
        (await ConnectAsync("one")).Status.Should().Be(HttpStatusCode.Created);
        (await ConnectAsync("two")).Status.Should().Be(HttpStatusCode.Created);
        (await ListAsync()).Should().Contain("\"hasRoom\":true");

        var both = await Task.WhenAll(ConnectAsync("three"), ConnectAsync("four"));

        both.Count(r => r.Status == HttpStatusCode.Created).Should().Be(1);
        var refused = both.Single(r => r.Status != HttpStatusCode.Created);
        refused.Status.Should().Be(HttpStatusCode.UnprocessableEntity, refused.Text);
        refused.Text.Should().Contain("plan.limit_reached");
        (await ListAsync()).Should().Contain("\"hasRoom\":false");
    }

    [Fact]
    public async Task TheMigration_GivesPublishedPlansTheLimit_AndNeverChangesOneThatExists()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        _ = _host.Services; // the host start seeds the plan catalog
        await owner.Database.ExecuteSqlRawAsync(
            "UPDATE billing.plan_limits l SET limit_value = 7 FROM billing.plans p WHERE p.id = l.plan_id AND p.tier = 'Pro' AND l.feature_code = 'CONNECTION_COUNT'");
        await owner.Database.ExecuteSqlRawAsync(
            "DELETE FROM billing.plan_limits l USING billing.plans p WHERE p.id = l.plan_id AND p.tier <> 'Pro' AND l.feature_code = 'CONNECTION_COUNT'");

        await owner.Database.ExecuteSqlRawAsync(AddConnectionCountPlanLimit.Backfill);
        await owner.Database.ExecuteSqlRawAsync(AddConnectionCountPlanLimit.Backfill);

        var limits = await owner.Database.SqlQueryRaw<string>(
            "SELECT p.tier || ' ' || l.limit_value || ' ' || l.is_unlimited AS \"Value\" FROM billing.plan_limits l " +
            "JOIN billing.plans p ON p.id = l.plan_id WHERE l.feature_code = 'CONNECTION_COUNT' ORDER BY p.tier").ToListAsync();
        limits.Should().Equal("Enterprise 0 true", "Free 3 false", "Pro 7 false");
    }

    private async Task<string> ListAsync()
    {
        using var client = _host.CreateClient();
        using (var scope = _host.Services.CreateScope())
            client.DefaultRequestHeaders.Authorization =
                new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(_a.User));
        return await client.GetStringAsync($"/api/v1/workspaces/{_a.WorkspaceId}/integrations");
    }

    private async Task<(HttpStatusCode Status, string Text)> ConnectAsync(string name)
    {
        using var client = _host.CreateClient();
        using (var scope = _host.Services.CreateScope())
            client.DefaultRequestHeaders.Authorization =
                new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(_a.User));
        using var response = await client.PostAsJsonAsync(
            $"/api/v1/workspaces/{_a.WorkspaceId}/integrations/webhooks", new { url = $"https://hooks.example.test/{name}" });
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }
}
