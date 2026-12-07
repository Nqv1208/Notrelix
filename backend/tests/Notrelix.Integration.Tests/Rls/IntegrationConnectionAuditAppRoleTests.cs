using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Identity.Users;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// A webhook's life as the Owner sees it on the application role: connect, pause and disconnect each write one audit row
/// in the same transaction, and the connection's activity endpoint reads the three back, newest first, with their
/// action codes. The signing secret appears in the connect answer and in no audit row.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class IntegrationConnectionAuditAppRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;

    public IntegrationConnectionAuditAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "c-audit-owner@example.com", "Own", "hash");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task<HttpClient> ClientFor(User who, WebApplicationFactory<Program> factory)
    {
        string token;
        using (var scope = factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    [Fact]
    public async Task ConnectPauseDisconnect_WriteThreeRows_ThatTheActivityEndpointReadsBackNewestFirst()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = await ClientFor(_a.User, factory);
        var connections = $"/api/v1/workspaces/{_a.WorkspaceId}/integrations";

        var connect = await owner.PostAsJsonAsync($"{connections}/webhooks", new { url = "https://hooks.example.test/audit" });
        connect.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await connect.Content.ReadFromJsonAsync<JsonElement>();
        var connectionId = created.GetProperty("connection").GetProperty("id").GetGuid();
        var signingSecret = created.GetProperty("signingSecret").GetString()!;

        (await owner.PostAsync($"{connections}/{connectionId}/pause", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await owner.DeleteAsync($"{connections}/{connectionId}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var page = await owner.GetFromJsonAsync<JsonElement>($"{connections}/{connectionId}/activity");
        var actions = page.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("action").GetString()).ToList();
        actions.Should().Equal("IntegrationDisconnected", "IntegrationPaused", "IntegrationConnected");

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        var rows = await ctx.EnterpriseAuditLogs.AsNoTracking()
            .Where(a => a.WorkspaceId == _a.WorkspaceId && a.ResourceId == connectionId)
            .ToListAsync();
        rows.Should().HaveCount(3);
        foreach (var row in rows)
        {
            row.ResourceKind.Should().Be("integrations.connection");
            row.ActorUserId.Should().Be(_a.User.Id);
            row.AfterJson.Should().NotBeNull();
            var payload = row.AfterJson!.RootElement;
            payload.GetProperty("provider").GetString().Should().Be("Webhook");
            payload.GetRawText().Should().NotContain(signingSecret);
        }
    }
}
