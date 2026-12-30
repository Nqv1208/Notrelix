using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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
/// Changing the address of an outgoing webhook on the application role: the Owner moves the address, the signing secret and
/// its version stay, a stale version is refused, a refused address and a taken address change nothing, and the Owner of another
/// workspace cannot move the address of a connection that is not theirs. A control shows the route itself works for its Owner.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class IntegrationWebhookAddressAppRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private const string OldUrl = "https://hooks.example.test/a-old";

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private Guid _connectionA;

    public IntegrationWebhookAddressAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "addr-a@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "addr-b@example.com", "Bbb", "hash");

        var connection = IntegrationConnection.Create(
            _a.AccountId, _a.WorkspaceId, IntegrationProvider.Webhook, _a.User.Id, Now, targetUrl: OldUrl);
        connection.RotateSecret("1", SecretRef.Create("opaque-a-reference"), _a.User.Id, Now);
        _connectionA = connection.Id;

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

    private async Task<IntegrationConnection> ConnectionAAsync()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        return await ctx.IntegrationConnections.IgnoreQueryFilters().SingleAsync(c => c.Id == _connectionA);
    }

    private string Address(Guid workspaceId) => $"/api/v1/workspaces/{workspaceId}/integrations/{_connectionA}/webhook-address";

    [Fact]
    public async Task TheOwner_MovesTheAddress_TheSecretStays_AndTheActivityReadsItBack()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = ClientFor(_a.User, factory);
        var before = await ConnectionAAsync();

        var response = await owner.PutAsJsonAsync(
            Address(_a.WorkspaceId), new { url = "https://hooks.example.test/a-new", expectedVersion = before.Version });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var after = await ConnectionAAsync();
        after.TargetUrl.Should().Be("https://hooks.example.test/a-new");
        after.CurrentSecretVersion.Should().Be("1");
        after.SecretRotatedAt.Should().Be(before.SecretRotatedAt);
        after.Version.Should().BeGreaterThan(before.Version);

        var page = await owner.GetFromJsonAsync<JsonElement>(
            $"/api/v1/workspaces/{_a.WorkspaceId}/integrations/{_connectionA}/activity");
        page.GetProperty("items").EnumerateArray().Select(r => r.GetProperty("action").GetString())
            .Should().Contain("IntegrationAddressChanged");
    }

    [Fact]
    public async Task AStaleVersion_AnAddressThatIsRefused_AndAnAddressThatIsTaken_ChangeNothing()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = ClientFor(_a.User, factory);
        var before = await ConnectionAAsync();
        var other = await owner.PostAsJsonAsync(
            $"/api/v1/workspaces/{_a.WorkspaceId}/integrations/webhooks", new { url = "https://hooks.example.test/a-other" });
        other.StatusCode.Should().Be(HttpStatusCode.Created);
        var version = (await ConnectionAAsync()).Version;

        var stale = await owner.PutAsJsonAsync(Address(_a.WorkspaceId), new { url = "https://hooks.example.test/x", expectedVersion = version + 5 });
        var refused = await owner.PutAsJsonAsync(Address(_a.WorkspaceId), new { url = "http://169.254.169.254/latest", expectedVersion = version });
        var taken = await owner.PutAsJsonAsync(Address(_a.WorkspaceId), new { url = "https://hooks.example.test/a-other", expectedVersion = version });

        stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        taken.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var after = await ConnectionAAsync();
        after.TargetUrl.Should().Be(OldUrl);
        after.Version.Should().Be(before.Version);
    }

    [Fact]
    public async Task AnOwnerOfAnotherWorkspace_CannotMoveTheAddress_ByEitherRoute()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var intruder = ClientFor(_b.User, factory);
        var before = await ConnectionAAsync();

        foreach (var workspace in new[] { _a.WorkspaceId, _b.WorkspaceId })
        {
            var response = await intruder.PutAsJsonAsync(
                Address(workspace), new { url = "https://hooks.example.test/intruder", expectedVersion = before.Version });
            new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound }.Should().Contain(response.StatusCode, $"via workspace {workspace}");
        }

        var after = await ConnectionAAsync();
        after.TargetUrl.Should().Be(OldUrl);
        after.Version.Should().Be(before.Version);
    }
}
