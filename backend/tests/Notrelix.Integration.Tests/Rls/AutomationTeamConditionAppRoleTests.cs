using Notrelix.Application.Features.Workspaces.Teams.Services;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Workspaces.Teams;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The team read behind a rule's team condition, on the background login the rule evaluator runs on, under the workspace
/// tenant of the trigger: it sees that workspace's teams and nothing of another workspace.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AutomationTeamConditionAppRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private Guid _userId;
    private Guid _teamId;

    public AutomationTeamConditionAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-team-condition@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-team-condition@example.com", "Bbb", "hash");
        _userId = (await AppRoleMembers.AddAsync(_fixture, _a, "Mem", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash")).Id;

        var now = DateTimeOffset.UtcNow;
        var team = Team.Create(_a.AccountId, _a.WorkspaceId, "Finance", _a.User.Id, now);
        team.AddMember(_userId, TeamMemberRole.Member, _a.User.Id, now);
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        owner.Teams.Add(team);
        await owner.SaveChangesAsync();
        _teamId = team.Id;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<(int Current, int Active)> ReadAsync(AppRoleTenant tenantOfTheTrigger, Guid workspaceAsked)
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(tenantOfTheTrigger.AccountId, tenantOfTheTrigger.WorkspaceId, userId: null);
        await using var worker = _fixture.CreateWorkerContext(tenant);
        await using var transaction = await worker.Database.BeginTransactionAsync();
        var rls = new Notrelix.Infrastructure.Data.Rls.RlsSessionContext(
            worker, Microsoft.Extensions.Options.Options.Create(new Notrelix.Application.Common.Data.Rls.RlsOptions { Enabled = true, SetSessionContext = true }), tenant);
        await rls.ApplyAsync(CancellationToken.None);
        var facts = new TeamMembershipFacts(worker);
        return (
            (await facts.CurrentTeamIdsAsync(workspaceAsked, _userId, [_teamId], CancellationToken.None)).Count,
            (await facts.ActiveTeamIdsAsync(workspaceAsked, [_teamId], CancellationToken.None)).Count);
    }

    [Fact]
    public async Task TheTeamOfTheTriggersWorkspace_IsRead() =>
        (await ReadAsync(_a, _a.WorkspaceId)).Should().Be((1, 1));

    [Fact]
    public async Task ATriggerOfAnotherWorkspace_ReadsNoTeam()
    {
        (await ReadAsync(_b, _b.WorkspaceId)).Should().Be((0, 0));
        (await ReadAsync(_b, _a.WorkspaceId)).Should().Be((0, 0), "the tenant of the trigger does not reach a workspace it is not in");
    }
}
