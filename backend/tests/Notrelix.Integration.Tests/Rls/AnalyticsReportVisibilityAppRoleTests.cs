using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Governance.Permissions;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The work reports count only the Boards the caller may read, over the production graph on the application role:
/// a Workspace member does not count a Private Board they cannot open and is refused its board report like a
/// made-up id, a Guest holding no share reads an empty report (not an error), and a Board shared with the Guest
/// afterwards shows on the next request. The Board's creator still counts and reads it.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AnalyticsReportVisibilityAppRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private User _member = null!;
    private User _guest = null!;
    private Guid _secret;
    private WebApplicationFactory<Program>? _factory;

    public AnalyticsReportVisibilityAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-report-visibility@example.com", "Aaa", "hash");
        _member = await AppRoleMembers.AddAsync(_fixture, _a, "ReportMember", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        _guest = await AppRoleMembers.AddAsync(_fixture, _a, "ReportGuest", WorkspaceRole.Guest, WorkspaceMemberStatus.Active, "hash");

        var secret = Board.Create(_a.AccountId, _a.WorkspaceId, _a.User.Id, "Secret plan", null, Now, BoardVisibility.Private);
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.Boards.Add(secret);
        await ctx.SaveChangesAsync();
        _secret = secret.Id;
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private async Task<(HttpStatusCode Status, JsonNode? Json)> GetAsync(User who, string url)
    {
        string token;
        using (var scope = Factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var response = await client.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, response.IsSuccessStatusCode ? JsonNode.Parse(body) : null);
    }

    private async Task<int> BoardCountAsync(User who)
    {
        var result = await GetAsync(who, $"/api/v1/workspaces/{_a.WorkspaceId}/work-report");
        result.Status.Should().Be(HttpStatusCode.OK);
        return result.Json!["boardCount"]!.GetValue<int>();
    }

    [Fact]
    public async Task AMemberDoesNotCountAPrivateBoardTheyCannotRead_ButItsCreatorDoes()
    {
        (await BoardCountAsync(_member)).Should().Be(1, "only the Workspace-visible Board is the member's to read");
        (await BoardCountAsync(_a.User)).Should().Be(2, "the creator reads the Private Board too");
    }

    [Fact]
    public async Task ThePrivateBoardsOwnReport_IsRefusedLikeAMadeUpBoardToMemberAndGuest_ButOpenToItsCreator()
    {
        var made = $"/api/v1/boards/{Guid.NewGuid()}/report";
        var secret = $"/api/v1/boards/{_secret}/report";

        var madeUp = await GetAsync(_member, made);
        madeUp.Status.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Forbidden);
        (await GetAsync(_member, secret)).Status.Should().Be(madeUp.Status, "a member cannot tell a hidden Board from a made-up one");
        (await GetAsync(_guest, secret)).Status.Should().Be(madeUp.Status, "a Guest cannot tell either");

        (await GetAsync(_a.User, secret)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AGuestWithNoShareReadsAnEmptyReport_AndABoardSharedAfterwardsShowsOnTheNextRequest()
    {
        (await BoardCountAsync(_guest)).Should().Be(0, "nothing is shared with the Guest: an empty report, not an error");

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using (var ctx = _fixture.CreateOwnerContext(system))
        {
            ctx.ResourcePermissions.Add(ResourcePermission.Grant(
                _a.AccountId, _a.WorkspaceId, ResourceKind.Create("work-management.board"), _secret,
                PermissionSubjectType.User, _guest.Id, PermissionLevel.Viewer, _a.User.Id, Now));
            await ctx.SaveChangesAsync();
        }

        (await BoardCountAsync(_guest)).Should().Be(1);
        (await GetAsync(_guest, $"/api/v1/boards/{_secret}/report")).Status.Should().Be(HttpStatusCode.OK);
    }
}
