using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Application.Features.Analytics.Projections.WorkItemPlacement;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// work-item-count v1 over the production graph on the application role: a member counts only the Boards they may
/// read (the creator of a Private Board counts it too), archive and grouping views add up, a workspace whose
/// projection holds nothing is Unavailable rather than 0 and never shows another tenant's rows, an outsider is
/// answered like a made-up workspace, and a date range is a validation error.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AnalyticsWorkItemCountAppRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _member = null!;
    private Guid _secret;
    private readonly Guid _g1 = Guid.CreateVersion7();
    private readonly Guid _g2 = Guid.CreateVersion7();
    private WebApplicationFactory<Program>? _factory;

    public AnalyticsWorkItemCountAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-item-count@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-item-count@example.com", "Bbb", "hash");
        _member = await AppRoleMembers.AddAsync(_fixture, _a, "CountMember", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");

        var secret = Board.Create(_a.AccountId, _a.WorkspaceId, _a.User.Id, "Secret plan", null, Now, BoardVisibility.Private);
        _secret = secret.Id;
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.Boards.Add(secret);
        // Open Board: 3 active + 1 archived in group 1, 2 active in group 2. Private Board: 2 active + 1 archived.
        Place(ctx, _a.BoardId, _g1, false, 3);
        Place(ctx, _a.BoardId, _g1, true, 1);
        Place(ctx, _a.BoardId, _g2, false, 2);
        Place(ctx, secret.Id, _g1, false, 2);
        Place(ctx, secret.Id, _g1, true, 1);
        await ctx.SaveChangesAsync();
    }

    private void Place(Notrelix.Infrastructure.Data.ApplicationDbContext ctx, Guid board, Guid group, bool archived, int count)
    {
        for (var i = 0; i < count; i++)
            ctx.WorkspaceWorkItemPlacements.Add(WorkspaceWorkItemPlacementProjection.Upsert(
                _a.AccountId, _a.WorkspaceId, Guid.CreateVersion7(), board, group, archived, 1, Now));
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private async Task<(HttpStatusCode Status, JsonNode? Json)> GetAsync(User who, Guid workspaceId, string query = "")
    {
        string token;
        using (var scope = Factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var response = await client.GetAsync($"/api/v1/workspaces/{workspaceId}/metrics/work-item-count{query}");
        var body = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, response.IsSuccessStatusCode ? JsonNode.Parse(body) : null);
    }

    [Fact]
    public async Task AMemberCountsOnlyTheBoardsTheyMayRead_ButTheCreatorOfAPrivateBoardCountsIt()
    {
        var member = await GetAsync(_member, _a.WorkspaceId);
        member.Status.Should().Be(HttpStatusCode.OK);
        member.Json!["state"]!.GetValue<string>().Should().Be("Available");
        member.Json["metricId"]!.GetValue<string>().Should().Be("work-item-count");
        member.Json["active"]!.GetValue<int>().Should().Be(5);
        member.Json["archived"]!.GetValue<int>().Should().Be(1);

        var owner = await GetAsync(_a.User, _a.WorkspaceId);
        owner.Json!["active"]!.GetValue<int>().Should().Be(7);
        owner.Json["archived"]!.GetValue<int>().Should().Be(2);
    }

    [Fact]
    public async Task ArchiveStateAndGroupingNarrowTheFigures()
    {
        var active = await GetAsync(_a.User, _a.WorkspaceId, "?archive=active");
        active.Json!["active"]!.GetValue<int>().Should().Be(7);
        active.Json["archived"].Should().BeNull();

        var byGroup = await GetAsync(_member, _a.WorkspaceId, "?groupBy=group");
        var rows = byGroup.Json!["rows"]!.AsArray();
        rows.Should().HaveCount(2, "the member reads the open Board's two groups only");
        rows.Sum(r => r!["active"]!.GetValue<int>()).Should().Be(5);

        var byBoard = await GetAsync(_a.User, _a.WorkspaceId, "?groupBy=board");
        byBoard.Json!["rows"]!.AsArray().Should().HaveCount(2);
    }

    [Fact]
    public async Task AWorkspaceWhoseProjectionIsEmptyIsUnavailableNotZero_AndNeverShowsAnotherTenantsRows()
    {
        var other = await GetAsync(_b.User, _b.WorkspaceId);

        other.Status.Should().Be(HttpStatusCode.OK);
        other.Json!["state"]!.GetValue<string>().Should().Be("Unavailable");
        other.Json["active"].Should().BeNull();
        other.Json["archived"].Should().BeNull();
    }

    [Fact]
    public async Task AnOutsiderIsAnsweredLikeAMadeUpWorkspace_AndADateRangeIsRefused()
    {
        var made = await GetAsync(_b.User, Guid.NewGuid());
        var foreign = await GetAsync(_b.User, _a.WorkspaceId);
        made.Status.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Forbidden);
        foreign.Status.Should().Be(made.Status);

        (await GetAsync(_a.User, _a.WorkspaceId, "?from=2026-01-01")).Status.Should().Be(HttpStatusCode.BadRequest);
        (await GetAsync(_a.User, _a.WorkspaceId, "?archive=sometimes")).Status.Should().Be(HttpStatusCode.BadRequest);
    }
}
