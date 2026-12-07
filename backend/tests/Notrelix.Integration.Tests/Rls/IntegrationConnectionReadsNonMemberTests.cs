using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The three reads behind the connection detail page (activity, used-by, disconnect impact). Each is for the members who
/// manage integrations: a person outside the Workspace gets the same refusal for a connection that exists there and for an
/// id that never existed, a Workspace Member without ManageIntegrations is refused, and an Owner reads all three. The
/// statuses are compared, not the bodies (each answer carries its own correlation id). Proven over the real production
/// graph on the application role.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class IntegrationConnectionReadsNonMemberTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly string[] Reads = ["activity", "used-by", "disconnect-impact"];

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private User _stranger = null!;
    private User _member = null!;
    private Guid _connectionId;

    public IntegrationConnectionReadsNonMemberTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "c-reads-owner@example.com", "Own", "hash");
        _stranger = await AppRoleUsers.AddAsync(_fixture, "c-reads-stranger@example.com", "Str", "hash");
        _member = await AppRoleMembers.AddAsync(_fixture, _a, "Mem", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");

        var connection = IntegrationConnection.Create(
            _a.AccountId, _a.WorkspaceId, IntegrationProvider.Webhook, _a.User.Id, Now, targetUrl: "https://hooks.example.test/reads");
        connection.RotateSecret("1", SecretRef.Create("opaque-reads-reference"), _a.User.Id, Now);
        _connectionId = connection.Id;

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.IntegrationConnections.Add(connection);
        await ctx.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<HttpStatusCode> GetAsync(
        User who, Guid workspaceId, Guid connectionId, string read, WebApplicationFactory<Program> factory)
    {
        string token;
        using (var scope = factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var response = await client.GetAsync($"/api/v1/workspaces/{workspaceId}/integrations/{connectionId}/{read}");
        return response.StatusCode;
    }

    [Fact]
    public async Task Stranger_GetsTheSameRefusal_ForAnExistingConnectionAndAMadeUpId_OnEveryRead()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

        foreach (var read in Reads)
        {
            var found = await GetAsync(_stranger, _a.WorkspaceId, _connectionId, read, factory);
            var made = await GetAsync(_stranger, _a.WorkspaceId, Guid.NewGuid(), read, factory);

            new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound }.Should().Contain(made, read);
            found.Should().Be(made, $"{read}: a connection the stranger cannot see is answered like one that does not exist");
        }
    }

    [Fact]
    public async Task Member_WithoutManageIntegrations_IsRefused_OnEveryRead()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

        foreach (var read in Reads)
        {
            var status = await GetAsync(_member, _a.WorkspaceId, _connectionId, read, factory);

            status.Should().Be(HttpStatusCode.Forbidden, read);
        }
    }

    [Fact]
    public async Task Owner_ReadsEveryOne()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

        foreach (var read in Reads)
        {
            var status = await GetAsync(_a.User, _a.WorkspaceId, _connectionId, read, factory);

            status.Should().Be(HttpStatusCode.OK, read);
        }
    }
}
