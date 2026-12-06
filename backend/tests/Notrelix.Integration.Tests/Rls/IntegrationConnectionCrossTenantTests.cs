using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.SharedKernel;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The connection lifecycle across tenants (UC-INT-B01 to B04, UC-INT-E02, UC-INT-F02, UC-INT-F05): an Owner of
/// Workspace A who names Workspace B's connection, or Workspace B itself, is refused on every write and read, and nothing
/// of B changes. Proven over the real production graph on the application role; a control shows that B's own Owner
/// is let through, so the refusals are not a broken route.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class IntegrationConnectionCrossTenantTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly HttpStatusCode[] Refusals = [HttpStatusCode.Forbidden, HttpStatusCode.NotFound];

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private Guid _connectionB;

    public IntegrationConnectionCrossTenantTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "conn-a@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "conn-b@example.com", "Bbb", "hash");

        var connection = IntegrationConnection.Create(
            _b.AccountId, _b.WorkspaceId, IntegrationProvider.Webhook, _b.User.Id, Now, targetUrl: "https://hooks.example.test/b");
        connection.RotateSecret("1", SecretRef.Create("opaque-b-reference"), _b.User.Id, Now);
        _connectionB = connection.Id;

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.IntegrationConnections.Add(connection);
        await ctx.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static HttpClient ClientFor(User who, WebApplicationFactory<Program> factory)
    {
        string token;
        using (var scope = factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    private async Task<IntegrationConnection> ConnectionBAsync()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        return await ctx.IntegrationConnections.IgnoreQueryFilters().SingleAsync(c => c.Id == _connectionB);
    }

    private string Base(Guid workspaceId) => $"/api/v1/workspaces/{workspaceId}/integrations";

    [Fact]
    public async Task AnOwnerOfAnotherWorkspace_CannotTouchTheConnection_ByEitherRoute()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var client = ClientFor(_a.User, factory);
        var before = await ConnectionBAsync();

        // The connection of B named under B's workspace (not a member), and named under A's own workspace (a member).
        foreach (var workspace in new[] { _b.WorkspaceId, _a.WorkspaceId })
        {
            var root = $"{Base(workspace)}/{_connectionB}";
            var answers = new Dictionary<string, HttpStatusCode>
            {
                ["pause"] = (await client.PostAsync($"{root}/pause", null)).StatusCode,
                ["resume"] = (await client.PostAsync($"{root}/resume", null)).StatusCode,
                ["test"] = (await client.PostAsync($"{root}/test", null)).StatusCode,
                ["secret"] = (await client.PostAsJsonAsync($"{root}/secret", new { expectedVersion = before.Version })).StatusCode,
                ["disconnect"] = (await client.DeleteAsync(root)).StatusCode,
                ["read"] = (await client.GetAsync(root)).StatusCode,
                ["deliveries"] = (await client.GetAsync($"{root}/deliveries")).StatusCode,
            };

            foreach (var (action, status) in answers)
                Refusals.Should().Contain(status, $"{action} on B's connection via workspace {workspace} must be refused");
        }

        var after = await ConnectionBAsync();
        after.Status.Should().Be(IntegrationConnectionStatus.Active);
        after.Version.Should().Be(before.Version, "no refused call may change B's connection");
        after.CurrentSecretVersion.Should().Be("1");
    }

    [Fact]
    public async Task AnOwnerOfAnotherWorkspace_CannotConnectAWebhook_IntoIt()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var client = ClientFor(_a.User, factory);

        var response = await client.PostAsJsonAsync($"{Base(_b.WorkspaceId)}/webhooks", new { url = "https://hooks.example.test/intruder" });

        Refusals.Should().Contain(response.StatusCode);
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        (await ctx.IntegrationConnections.IgnoreQueryFilters()
            .AnyAsync(c => c.WorkspaceId == _b.WorkspaceId && c.TargetUrl == "https://hooks.example.test/intruder"))
            .Should().BeFalse("a refused connect creates nothing in the other workspace");
    }

    [Fact]
    public async Task TheOwnerOfTheWorkspace_IsLetThrough_SoTheRefusalsAboveAreNotABrokenRoute()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var client = ClientFor(_b.User, factory);

        var paused = await client.PostAsync($"{Base(_b.WorkspaceId)}/{_connectionB}/pause", null);

        paused.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ConnectionBAsync()).Status.Should().Be(IntegrationConnectionStatus.Paused);
    }

    [Fact]
    public async Task TheDeliveryLog_IsReadNewestFirst_InCursorPages_WithNoPayloadOrSecret()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        var ids = new List<Guid>();
        await using (var ctx = _fixture.CreateOwnerContext(system))
        {
            for (var minute = 0; minute < 3; minute++)
            {
                var entry = Notrelix.Domain.Integrations.Webhooks.OutboundDeliveryLogEntry.Create(
                    Guid.CreateVersion7(), _b.AccountId, _b.WorkspaceId, _connectionB, "item.created", Now.AddMinutes(minute));
                entry.RecordDelivered(200, Now.AddMinutes(minute));
                ctx.OutboundDeliveryLog.Add(entry);
                ids.Add(entry.Id);
            }

            await ctx.SaveChangesAsync();
        }

        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var client = ClientFor(_b.User, factory);
        var url = $"{Base(_b.WorkspaceId)}/{_connectionB}/deliveries";

        var first = await client.GetFromJsonAsync<System.Text.Json.JsonElement>($"{url}?limit=2");
        var firstIds = first.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();
        var cursor = first.GetProperty("nextCursor").GetString();
        var second = await client.GetFromJsonAsync<System.Text.Json.JsonElement>($"{url}?limit=2&cursor={Uri.EscapeDataString(cursor!)}");
        var secondIds = second.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();

        firstIds.Should().Equal(new[] { ids[2], ids[1] }, "newest first");
        secondIds.Should().Equal(new[] { ids[0] }, "the next page continues where the first stopped, with no overlap");
        second.GetProperty("nextCursor").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        var names = first.GetProperty("items")[0].EnumerateObject().Select(p => p.Name).ToList();
        names.Should().BeEquivalentTo(
            "id", "eventType", "status", "attemptCount", "responseStatusCode", "failureClass", "skipReason",
            "createdAt", "updatedAt", "deliveredAt");
    }
}
