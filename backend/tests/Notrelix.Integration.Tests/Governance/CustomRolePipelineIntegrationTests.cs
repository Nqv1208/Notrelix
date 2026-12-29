using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Realtime;
using Notrelix.Application.Features.Billing.Public;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Billing.Public.Seats;
using Notrelix.Application.Features.Governance.Roles;
using Notrelix.Application.Features.Governance.Roles.Commands.ArchiveCustomRole;
using Notrelix.Application.Features.Governance.Roles.Commands.AssignCustomRole;
using Notrelix.Application.Features.Governance.Roles.Commands.CreateCustomRole;
using Notrelix.Application.Features.Governance.Roles.Commands.RemoveCustomRoleAssignment;
using Notrelix.Application.Features.Governance.Roles.Commands.UpdateCustomRole;
using Notrelix.Application.Features.Governance.Roles.Queries.GetMyEffectiveAccess;
using Notrelix.Application.Features.Governance.Roles.Queries.ListCustomRoles;
using Notrelix.Application.Features.Governance.Roles.Queries.ListWorkspaceRoles;
using Notrelix.Application.Features.WorkManagement.Boards.Commands.CreateBoardInWorkspace;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Governance;
using Notrelix.Domain.Common.Auditing;
using Notrelix.Domain.Governance.Permissions;
using Notrelix.Domain.Governance.Roles;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Workspaces.OrgTree;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Integration.Tests.Governance;

/// <summary>
/// Custom roles through the production pipeline (execution context, data session, access control, idempotency, the real
/// handlers) on PostgreSQL, run as the application database role so row-level security applies: who may define and
/// assign a role, what is refused and leaves nothing behind, that a role of another account is as missing as an unknown
/// one, and that a granted or removed role changes what the person can do on the next request. The plan fact is a
/// switchable double (the real plan catalog is Billing's); every other fact is the production one.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class CustomRolePipelineIntegrationTests : IAsyncLifetime
{
    private readonly PostgresTestContainer _db;
    private readonly OrgTreeTestHost _host;
    private bool _enterprise = true;
    private bool _seatFree = true;
    private Mock<IAccessChangeSignal> _signal = new();
    private Mock<IAuditService> _audit = new();

    public CustomRolePipelineIntegrationTests(PostgresTestContainer db)
    {
        _db = db;
        _host = new OrgTreeTestHost(db);
    }

    public async Task InitializeAsync()
    {
        await new DatabaseReset(_db.OwnerConnectionString).ResetAsync();
        _enterprise = true;
        _seatFree = true;
        _signal = new Mock<IAccessChangeSignal>();
        _audit = new Mock<IAuditService>();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static readonly string[] None = [];

    private void Register(IServiceCollection services)
    {
        // The serving process runs as the application role: row-level security applies to every read and write here.
        services.AddScoped<ApplicationDbContext>(sp => _db.CreateAppContext(sp.GetRequiredService<ICurrentTenantContext>()));
        services.AddSingleton(_signal.Object);
        services.AddSingleton(_audit.Object);
        services.AddSingleton(Mock.Of<IBillingCapabilityFacts>(f =>
            f.GetCapabilityAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>())
            == Task.FromResult<BillingCapabilityFact?>(new BillingCapabilityFact(_enterprise, null, 0, null))));
        services.AddSingleton(Mock.Of<IBillingSeatGate>(g =>
            g.AdmitAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>())
            == Task.FromResult(_seatFree ? BillingDecision.Allowed : BillingDecision.Refused(BillingRefusal.LimitReached))));
        services.AddScoped<CustomRoleChangeRecorder>();
        services.AddScoped<Notrelix.Application.Features.Workspaces.Members.Services.IWorkspaceGrantProjectionService,
            Notrelix.Infrastructure.Data.Authz.WorkspaceGrantProjectionServiceAdapter>();
    }

    private ServiceProvider As(Guid accountId, Guid userId) => _host.CreateProvider(accountId, userId, Register);

    private async Task<Guid> AddAccountMemberAsync(OrgStack stack, AccountRole role, string name)
    {
        var user = User.Create($"role-{Guid.NewGuid():N}@example.com", $"Role {name}", "hashed", OrgTreeTestHost.BaseTime, true);
        user.ConfirmEmail(user.Id, OrgTreeTestHost.BaseTime);
        await _host.WithSystemContextAsync(seed =>
        {
            seed.Users.Add(user);
            seed.AccountMembers.Add(AccountMember.Create(stack.AccountId, user.Id, role, stack.OwnerId, OrgTreeTestHost.BaseTime));
            return Task.CompletedTask;
        });
        // The access grant Accounts projects when a person joins: the row-level policy reads it.
        await _host.WithSystemContextAsync(seed =>
            new AccessGrantProjectionService(seed).SyncAccountMemberGrantAsync(stack.AccountId, user.Id, role, OrgTreeTestHost.BaseTime, CancellationToken.None));
        return user.Id;
    }

    private async Task<Guid> AddStrangerAsync()
    {
        var user = User.Create($"stranger-{Guid.NewGuid():N}@example.com", "Stranger", "hashed", OrgTreeTestHost.BaseTime, true);
        user.ConfirmEmail(user.Id, OrgTreeTestHost.BaseTime);
        await _host.WithSystemContextAsync(seed => { seed.Users.Add(user); return Task.CompletedTask; });
        return user.Id;
    }

    private static async Task<CustomRoleDto> SendRoleAsync(ServiceProvider provider, IRequest<Result<CustomRoleDto>> request, string? key = null)
    {
        var result = (Result<CustomRoleDto>)(await OrgTreeTestHost.SendIdempotentAsync(provider, request, key))!;
        return result.Data!;
    }

    private static CreateCustomRoleCommand Create(string name = "Reviewer", string baseRole = "Member", string[]? added = null, string[]? removed = null) =>
        new(name, null, baseRole, added ?? None, removed ?? ["CreateBoard"]);

    private Task<List<CustomRole>> RolesOfAsync(Guid accountId) =>
        _host.ReadAsync(c => c.CustomRoles.IgnoreQueryFilters().Include(r => r.Permissions).Where(r => r.AccountId == accountId).ToListAsync());

    private Task<int> ChangesAsync(Guid accountId, string? kind = null) =>
        _host.ReadAsync(c => c.CustomRoleChanges.IgnoreQueryFilters().CountAsync(x => x.AccountId == accountId && (kind == null || x.Kind == kind)));

    private Task<List<MemberRoleAssignment>> AssignmentsAsync(Guid workspaceId) =>
        _host.ReadAsync(c => c.MemberRoleAssignments.IgnoreQueryFilters().Where(a => a.WorkspaceId == workspaceId).ToListAsync());

    private static async Task<T> RefusedAsync<T>(Func<Task> act) where T : Exception
        => (await act.Should().ThrowAsync<T>()).Which;

    // ── UC-GOV-C01: create ──────────────────────────────────────────────────

    [Theory]
    [InlineData(AccountRole.Owner)]
    [InlineData(AccountRole.Admin)]
    public async Task Create_ByAnAccountOwnerOrAdmin_StoresTheRole_WithItsAuditFact(AccountRole role)
    {
        var stack = await _host.SeedWorkspaceAsync();
        var actor = role == AccountRole.Owner ? stack.OwnerId : await AddAccountMemberAsync(stack, role, "Admin");
        using var provider = As(stack.AccountId, actor);

        var created = await SendRoleAsync(provider, Create("  Reviewer  "));

        created.Name.Should().Be("Reviewer", "the name is stored trimmed");
        created.Status.Should().Be("Active");
        created.Version.Should().Be(1);
        created.MemberCount.Should().Be(0);
        var stored = (await RolesOfAsync(stack.AccountId)).Should().ContainSingle().Subject;
        stored.RemovedActions.Should().Equal("CreateBoard");
        (await ChangesAsync(stack.AccountId, "Created")).Should().Be(1);
        var listed = await OrgTreeTestHost.QueryAsync(provider, new ListCustomRolesQuery());
        listed.Roles.Should().ContainSingle().Which.Id.Should().Be(created.Id);
    }

    [Fact]
    public async Task Create_ByAnAccountMember_IsForbidden_AndStoresNothing()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var member = await _host.AddMemberAsync(stack, WorkspaceRole.Admin, "Workspace admin, account member");
        using var provider = As(stack.AccountId, member);

        await RefusedAsync<ForbiddenException>(() => OrgTreeTestHost.SendIdempotentAsync(provider, Create()));

        (await RolesOfAsync(stack.AccountId)).Should().BeEmpty();
        (await ChangesAsync(stack.AccountId)).Should().Be(0);
    }

    [Fact]
    public async Task Create_ByAPersonOutsideTheAccount_IsForbidden_AndStoresNothing()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var stranger = await AddStrangerAsync();
        using var provider = As(stack.AccountId, stranger);

        // An Account-scoped request names the caller's own session account, so there is nothing to hide: Forbidden.
        await RefusedAsync<ForbiddenException>(() => OrgTreeTestHost.SendIdempotentAsync(provider, Create()));

        (await RolesOfAsync(stack.AccountId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Create_InASuspendedAccount_IsRefused_AndStoresNothing()
    {
        var stack = await _host.SeedWorkspaceAsync();
        await _host.WithSystemContextAsync(async seed =>
            (await seed.Accounts.SingleAsync(a => a.Id == stack.AccountId)).Suspend(stack.OwnerId, OrgTreeTestHost.BaseTime));
        using var provider = As(stack.AccountId, stack.OwnerId);

        await RefusedAsync<ForbiddenException>(() => OrgTreeTestHost.SendIdempotentAsync(provider, Create()));

        (await RolesOfAsync(stack.AccountId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Create_WithADuplicateName_IsAConflict_AnyCaseAndSpacing()
    {
        var stack = await _host.SeedWorkspaceAsync();
        using var provider = As(stack.AccountId, stack.OwnerId);
        await SendRoleAsync(provider, Create("Reviewer"));

        var conflict = await RefusedAsync<ConflictException>(() => OrgTreeTestHost.SendIdempotentAsync(provider, Create("  rEVIEWER ")));

        conflict.ErrorCode.Should().Be("governance.role.name_taken");
        (await RolesOfAsync(stack.AccountId)).Should().ContainSingle();
    }

    [Theory]
    [InlineData("Member", new string[0], new string[0], GovernanceRuleCodes.Governance_Role_NoChanges)]
    [InlineData("Member", new[] { "ManageWorkspace" }, new string[0], GovernanceRuleCodes.Governance_Role_ActionLocked)]
    [InlineData("Member", new[] { "NoSuchAction" }, new string[0], GovernanceRuleCodes.Governance_Role_ActionUnknown)]
    [InlineData("Guest", new[] { "ViewBilling" }, new string[0], GovernanceRuleCodes.Governance_Role_GuestCannotAdd)]
    [InlineData("Member", new[] { "CreateBoard" }, new string[0], GovernanceRuleCodes.Governance_Role_ActionInBase)]
    [InlineData("Member", new string[0], new[] { "ManageWorkspaceSettings" }, GovernanceRuleCodes.Governance_Role_ActionNotInBase)]
    [InlineData("Owner", new[] { "ViewBilling" }, new string[0], GovernanceRuleCodes.Governance_Role_BaseInvalid)]
    public async Task Create_WithAnInvalidSet_IsRefusedWithItsOwnRuleCode_AndStoresNothing(string baseRole, string[] added, string[] removed, string ruleCode)
    {
        var stack = await _host.SeedWorkspaceAsync();
        using var provider = As(stack.AccountId, stack.OwnerId);

        var refused = await RefusedAsync<DomainBusinessRuleException>(() =>
            OrgTreeTestHost.SendIdempotentAsync(provider, Create("Bad", baseRole, added, removed)));

        refused.RuleCode.Should().Be(ruleCode);
        (await RolesOfAsync(stack.AccountId)).Should().BeEmpty();
        (await ChangesAsync(stack.AccountId)).Should().Be(0);
    }

    [Fact]
    public async Task Create_RetriedUnderTheSameKey_ReturnsTheSameRole_AndStoresOne()
    {
        var stack = await _host.SeedWorkspaceAsync();
        using var provider = As(stack.AccountId, stack.OwnerId);

        var first = await SendRoleAsync(provider, Create(), "role-key-1");
        var again = await SendRoleAsync(provider, Create(), "role-key-1");

        again.Id.Should().Be(first.Id);
        (await RolesOfAsync(stack.AccountId)).Should().ContainSingle();
        (await ChangesAsync(stack.AccountId, "Created")).Should().Be(1);
    }

    [Fact]
    public async Task Create_WhenThePlanHasNoCustomRoles_IsRefusedWithTheFeatureCode_AndStoresNothing()
    {
        _enterprise = false;
        var stack = await _host.SeedWorkspaceAsync();
        using var provider = As(stack.AccountId, stack.OwnerId);

        var refused = await RefusedAsync<ForbiddenException>(() => OrgTreeTestHost.SendIdempotentAsync(provider, Create()));

        refused.Code.Should().Be(Notrelix.Application.Common.Security.AccessDenialCodes.FeatureNotEnabled);
        (await RolesOfAsync(stack.AccountId)).Should().BeEmpty();
    }

    [Fact]
    public async Task ABillingRole_IsWrittenAndGivenByAnAccountOwnerOnly_AndManagingIncludesSeeing()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var admin = await AddAccountMemberAsync(stack, AccountRole.Admin, "Admin");
        var member = await _host.AddMemberAsync(stack, WorkspaceRole.Member);
        using var asAdmin = As(stack.AccountId, admin);
        using var asOwner = As(stack.AccountId, stack.OwnerId);

        var refused = await RefusedAsync<DomainBusinessRuleException>(() => OrgTreeTestHost.SendIdempotentAsync(
            asAdmin, Create("Pays", added: ["ManageBilling"], removed: [])));
        refused.RuleCode.Should().Be(GovernanceRuleCodes.Governance_Role_BillingOwnerOnly);
        (await RolesOfAsync(stack.AccountId)).Should().BeEmpty();

        var pays = await SendRoleAsync(asOwner, Create("Pays", added: ["ManageBilling"], removed: []));
        pays.AddedActions.Should().BeEquivalentTo("ManageBilling", "ViewBilling");

        // The Admin renames it, but cannot take the billing actions out of it.
        var renamed = await SendRoleAsync(asAdmin, new UpdateCustomRoleCommand(pays.Id, pays.Version, "Payers", null, ["ManageBilling"], None));
        var taken = await RefusedAsync<DomainBusinessRuleException>(() => OrgTreeTestHost.SendIdempotentAsync(
            asAdmin, new UpdateCustomRoleCommand(pays.Id, renamed.Version, "Payers", null, None, ["CreateBoard"])));
        taken.RuleCode.Should().Be(GovernanceRuleCodes.Governance_Role_BillingOwnerOnly);

        var workspaceOwner = await _host.AddMemberAsync(stack, WorkspaceRole.Owner, "Workspace owner, account member");
        using var asWorkspaceOwner = As(stack.AccountId, workspaceOwner);
        var given = await RefusedAsync<DomainBusinessRuleException>(() => OrgTreeTestHost.SendIdempotentAsync(
            asWorkspaceOwner, new AssignCustomRoleCommand(stack.WorkspaceId, member, pays.Id)));
        given.RuleCode.Should().Be(GovernanceRuleCodes.Governance_Role_BillingOwnerOnly);
        (await AssignmentsAsync(stack.WorkspaceId)).Should().BeEmpty();

        await OrgTreeTestHost.SendIdempotentAsync(asOwner, new AssignCustomRoleCommand(stack.WorkspaceId, member, pays.Id));
        (await AssignmentsAsync(stack.WorkspaceId)).Should().ContainSingle();

        // Nor can an account Admin take billing from the manager, by moving them to another role or by taking theirs off. This
        // one also owns the workspace, so only the billing right stands in the way.
        await _host.WithSystemContextAsync(seed =>
        {
            return seed.AccountMembers.IgnoreQueryFilters().Where(m => m.AccountId == stack.AccountId && m.UserId == workspaceOwner)
                .ExecuteUpdateAsync(set => set.SetProperty(m => m.Role, AccountRole.Admin));
        });
        await _host.WithSystemContextAsync(seed => new AccessGrantProjectionService(seed)
            .SyncAccountMemberGrantAsync(stack.AccountId, workspaceOwner, AccountRole.Admin, OrgTreeTestHost.BaseTime, CancellationToken.None));
        var plain = await SendRoleAsync(asOwner, Create("Plain", added: [], removed: ["CreateBoard"]));
        var moved = await RefusedAsync<DomainBusinessRuleException>(() => OrgTreeTestHost.SendIdempotentAsync(
            asWorkspaceOwner, new AssignCustomRoleCommand(stack.WorkspaceId, member, plain.Id)));
        moved.RuleCode.Should().Be(GovernanceRuleCodes.Governance_Role_BillingOwnerOnly);
        var removed = await RefusedAsync<DomainBusinessRuleException>(() => OrgTreeTestHost.SendIdempotentAsync(
            asWorkspaceOwner, new RemoveCustomRoleAssignmentCommand(stack.WorkspaceId, member)));
        removed.RuleCode.Should().Be(GovernanceRuleCodes.Governance_Role_BillingOwnerOnly);
        (await AssignmentsAsync(stack.WorkspaceId)).Should().ContainSingle();

        await OrgTreeTestHost.SendIdempotentAsync(asOwner, new AssignCustomRoleCommand(stack.WorkspaceId, member, plain.Id));
        await OrgTreeTestHost.SendIdempotentAsync(asOwner, new AssignCustomRoleCommand(stack.WorkspaceId, member, pays.Id));
        await OrgTreeTestHost.SendIdempotentAsync(asOwner, new RemoveCustomRoleAssignmentCommand(stack.WorkspaceId, member));
        (await AssignmentsAsync(stack.WorkspaceId)).Should().BeEmpty();
    }

    // ── UC-GOV-C02: change ──────────────────────────────────────────────────

    [Fact]
    public async Task Update_WithAStaleVersion_Is412_AndChangesNothing()
    {
        var stack = await _host.SeedWorkspaceAsync();
        using var provider = As(stack.AccountId, stack.OwnerId);
        var role = await SendRoleAsync(provider, Create());
        var changed = await SendRoleAsync(provider, new UpdateCustomRoleCommand(role.Id, role.Version, "Reviewer", null, None, ["CreateBoard", "CreatePage"]));
        changed.Version.Should().Be(2);

        var stale = await RefusedAsync<PreconditionFailedException>(() => OrgTreeTestHost.SendIdempotentAsync(
            provider, new UpdateCustomRoleCommand(role.Id, role.Version, "Renamed late", null, None, ["CreateBoard"])));

        stale.CurrentVersion.Should().Be(2);
        var stored = (await RolesOfAsync(stack.AccountId)).Single();
        stored.Name.Should().Be("Reviewer");
        stored.RemovedActions.Should().Equal("CreateBoard", "CreatePage");
        stored.Version.Should().Be(2);
    }

    [Fact]
    public async Task Update_WithIdenticalContent_KeepsTheVersion_AndRecordsNothing()
    {
        var stack = await _host.SeedWorkspaceAsync();
        using var provider = As(stack.AccountId, stack.OwnerId);
        var role = await SendRoleAsync(provider, Create());
        var before = await ChangesAsync(stack.AccountId);

        var same = await SendRoleAsync(provider, new UpdateCustomRoleCommand(role.Id, role.Version, "Reviewer", null, None, ["CreateBoard"]));

        same.Version.Should().Be(role.Version);
        (await ChangesAsync(stack.AccountId)).Should().Be(before);
        _signal.Verify(s => s.Workspace(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task Update_OfARoleAnotherAccountHolds_IsNotFound_AndTheRoleIsUntouched()
    {
        var mine = await _host.SeedWorkspaceAsync();
        var theirs = await _host.SeedWorkspaceAsync();
        using var asTheirs = As(theirs.AccountId, theirs.OwnerId);
        var role = await SendRoleAsync(asTheirs, Create("Theirs"));
        using var asMine = As(mine.AccountId, mine.OwnerId);

        await RefusedAsync<NotFoundException>(() => OrgTreeTestHost.SendIdempotentAsync(
            asMine, new UpdateCustomRoleCommand(role.Id, role.Version, "Hijacked", null, None, ["CreateBoard"])));
        await RefusedAsync<NotFoundException>(() => OrgTreeTestHost.SendIdempotentAsync(
            asMine, new ArchiveCustomRoleCommand(role.Id, role.Version, null)));

        var stored = (await RolesOfAsync(theirs.AccountId)).Single();
        stored.Name.Should().Be("Theirs");
        stored.Status.Should().Be(CustomRoleStatus.Active);
        stored.Version.Should().Be(1);
    }

    [Fact]
    public async Task Update_ByAnAccountMember_IsForbidden_AndAnArchivedRoleCannotBeChanged()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var member = await _host.AddMemberAsync(stack, WorkspaceRole.Member);
        using var owner = As(stack.AccountId, stack.OwnerId);
        using var asMember = As(stack.AccountId, member);
        var role = await SendRoleAsync(owner, Create());

        await RefusedAsync<ForbiddenException>(() => OrgTreeTestHost.SendIdempotentAsync(
            asMember, new UpdateCustomRoleCommand(role.Id, role.Version, "Mine now", null, None, ["CreateBoard"])));
        (await RolesOfAsync(stack.AccountId)).Single().Name.Should().Be("Reviewer");

        var archived = await SendRoleAsync(owner, new ArchiveCustomRoleCommand(role.Id, role.Version, null));
        var refused = await RefusedAsync<DomainBusinessRuleException>(() => OrgTreeTestHost.SendIdempotentAsync(
            owner, new UpdateCustomRoleCommand(role.Id, archived.Version, "Reviewer 2", null, None, ["CreateBoard"])));
        refused.RuleCode.Should().Be(GovernanceRuleCodes.Governance_Role_Archived);
    }

    [Fact]
    public async Task Update_OfAHeldRole_SignalsEveryWorkspaceThatHoldsIt_AndTheNewSetAppliesAtOnce()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var member = await _host.AddMemberAsync(stack, WorkspaceRole.Member);
        using var owner = As(stack.AccountId, stack.OwnerId);
        using var asMember = As(stack.AccountId, member);
        var role = await SendRoleAsync(owner, Create(removed: ["CreatePage"]));
        await OrgTreeTestHost.SendIdempotentAsync(owner, new AssignCustomRoleCommand(stack.WorkspaceId, member, role.Id));
        (await OrgTreeTestHost.QueryAsync(asMember, new GetMyEffectiveAccessQuery(stack.WorkspaceId))).RemovedActions.Should().Equal("CreatePage");

        var updated = await SendRoleAsync(owner, new UpdateCustomRoleCommand(role.Id, role.Version, "Reviewer", null, None, ["CreateBoard"]));

        updated.MemberCount.Should().Be(1);
        _signal.Verify(s => s.Workspace(stack.WorkspaceId), Times.Once);
        (await OrgTreeTestHost.QueryAsync(asMember, new GetMyEffectiveAccessQuery(stack.WorkspaceId))).RemovedActions.Should().Equal("CreateBoard");
        var denied = () => OrgTreeTestHost.SendIdempotentAsync(asMember, new CreateBoardInWorkspaceCommand(stack.WorkspaceId, "Late", null, null, null));
        await denied.Should().ThrowAsync<ForbiddenException>("the removed action applies on the next request");
    }

    // ── UC-GOV-C03: archive ─────────────────────────────────────────────────

    [Fact]
    public async Task Archive_OfAHeldRole_NeedsADestination_AndMovesEveryHolderWhenGiven()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var one = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "One");
        var two = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "Two");
        using var owner = As(stack.AccountId, stack.OwnerId);
        var role = await SendRoleAsync(owner, Create("Reviewer"));
        var target = await SendRoleAsync(owner, Create("Fallback", removed: ["CreatePage"]));
        foreach (var person in new[] { one, two })
            await OrgTreeTestHost.SendIdempotentAsync(owner, new AssignCustomRoleCommand(stack.WorkspaceId, person, role.Id));

        var needs = await RefusedAsync<DomainBusinessRuleException>(() => OrgTreeTestHost.SendIdempotentAsync(
            owner, new ArchiveCustomRoleCommand(role.Id, role.Version, null)));
        needs.RuleCode.Should().Be(GovernanceRuleCodes.Governance_Role_ArchiveNeedsTarget);
        (await RolesOfAsync(stack.AccountId)).Single(r => r.Id == role.Id).Status.Should().Be(CustomRoleStatus.Active);

        var stale = () => OrgTreeTestHost.SendIdempotentAsync(owner, new ArchiveCustomRoleCommand(role.Id, role.Version + 7, target.Id));
        await stale.Should().ThrowAsync<PreconditionFailedException>();
        (await AssignmentsAsync(stack.WorkspaceId)).Should().OnlyContain(a => a.CustomRoleId == role.Id);

        var archived = await SendRoleAsync(owner, new ArchiveCustomRoleCommand(role.Id, role.Version, target.Id));

        archived.Status.Should().Be("Archived");
        (await AssignmentsAsync(stack.WorkspaceId)).Should().HaveCount(2).And.OnlyContain(a => a.CustomRoleId == target.Id);
        _signal.Verify(s => s.Workspace(stack.WorkspaceId), Times.AtLeastOnce);
    }

    [Fact]
    public async Task Archive_WithTheBuiltInRoleAsDestination_ReleasesHolders_AndAnArchivedRoleIsNotAssignable()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var person = await _host.AddMemberAsync(stack, WorkspaceRole.Member);
        var other = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "Other");
        using var owner = As(stack.AccountId, stack.OwnerId);
        using var asPerson = As(stack.AccountId, person);
        var role = await SendRoleAsync(owner, Create());
        await OrgTreeTestHost.SendIdempotentAsync(owner, new AssignCustomRoleCommand(stack.WorkspaceId, person, role.Id));

        var archived = await SendRoleAsync(owner, new ArchiveCustomRoleCommand(role.Id, role.Version, null, MoveToBase: true));

        (await AssignmentsAsync(stack.WorkspaceId)).Should().BeEmpty();
        (await OrgTreeTestHost.QueryAsync(asPerson, new GetMyEffectiveAccessQuery(stack.WorkspaceId))).CustomRoleId.Should().BeNull();
        var again = await SendRoleAsync(owner, new ArchiveCustomRoleCommand(role.Id, archived.Version, null));
        again.Version.Should().Be(archived.Version, "archiving twice is a no-op");
        var assign = await RefusedAsync<DomainBusinessRuleException>(() => OrgTreeTestHost.SendIdempotentAsync(
            owner, new AssignCustomRoleCommand(stack.WorkspaceId, other, role.Id)));
        assign.RuleCode.Should().Be(GovernanceRuleCodes.Governance_Role_Archived);
    }

    [Fact]
    public async Task Archive_ByAnAccountMember_IsForbidden_AndTheRoleStaysActive()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var member = await _host.AddMemberAsync(stack, WorkspaceRole.Member);
        using var owner = As(stack.AccountId, stack.OwnerId);
        using var asMember = As(stack.AccountId, member);
        var role = await SendRoleAsync(owner, Create());

        await RefusedAsync<ForbiddenException>(() => OrgTreeTestHost.SendIdempotentAsync(
            asMember, new ArchiveCustomRoleCommand(role.Id, role.Version, null)));

        (await RolesOfAsync(stack.AccountId)).Single().Status.Should().Be(CustomRoleStatus.Active);
    }

    // ── UC-GOV-C04 / C05: assign and remove ─────────────────────────────────

    [Fact]
    public async Task AssignThenRemove_ChangesWhatThePersonCanDo_OnTheNextRequest()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var member = await _host.AddMemberAsync(stack, WorkspaceRole.Member);
        using var owner = As(stack.AccountId, stack.OwnerId);
        using var asMember = As(stack.AccountId, member);
        var role = await SendRoleAsync(owner, Create());
        var board = new CreateBoardInWorkspaceCommand(stack.WorkspaceId, "Board", null, null, null);

        await OrgTreeTestHost.SendIdempotentAsync(asMember, board);

        await OrgTreeTestHost.SendIdempotentAsync(owner, new AssignCustomRoleCommand(stack.WorkspaceId, member, role.Id));
        var access = await OrgTreeTestHost.QueryAsync(asMember, new GetMyEffectiveAccessQuery(stack.WorkspaceId));
        access.CustomRoleId.Should().Be(role.Id);
        access.RemovedActions.Should().Equal("CreateBoard");
        await RefusedAsync<ForbiddenException>(() => OrgTreeTestHost.SendIdempotentAsync(asMember, board with { Title = "Second" }));
        (await _host.ReadAsync(c => c.Boards.CountAsync(b => b.WorkspaceId == stack.WorkspaceId))).Should().Be(1);
        _signal.Verify(s => s.WorkspacePerson(stack.WorkspaceId, member), Times.Once);
        _audit.Verify(a => a.RecordAsync(stack.WorkspaceId, stack.OwnerId, "CustomRole.Assigned", It.IsAny<ResourceRef>(),
            It.IsAny<AuditMetadata>(), It.IsAny<AuditSeverity>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>(), It.IsAny<AuditChange?>()), Times.Once);

        await OrgTreeTestHost.SendIdempotentAsync(owner, new RemoveCustomRoleAssignmentCommand(stack.WorkspaceId, member));

        (await AssignmentsAsync(stack.WorkspaceId)).Should().BeEmpty();
        await OrgTreeTestHost.SendIdempotentAsync(asMember, board with { Title = "Third" });
        (await ChangesAsync(stack.AccountId, "Removed")).Should().Be(1);
    }

    [Fact]
    public async Task Assign_AgainWithTheSameRole_IsANoOp_AndADifferentRoleReplacesTheFirst()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var member = await _host.AddMemberAsync(stack, WorkspaceRole.Member);
        using var owner = As(stack.AccountId, stack.OwnerId);
        var first = await SendRoleAsync(owner, Create("First"));
        var second = await SendRoleAsync(owner, Create("Second", removed: ["CreatePage"]));
        await OrgTreeTestHost.SendIdempotentAsync(owner, new AssignCustomRoleCommand(stack.WorkspaceId, member, first.Id));
        var assigned = await ChangesAsync(stack.AccountId, "Assigned");

        await OrgTreeTestHost.SendIdempotentAsync(owner, new AssignCustomRoleCommand(stack.WorkspaceId, member, first.Id));
        (await ChangesAsync(stack.AccountId, "Assigned")).Should().Be(assigned, "an assignment already held records nothing");

        await OrgTreeTestHost.SendIdempotentAsync(owner, new AssignCustomRoleCommand(stack.WorkspaceId, member, second.Id));
        (await AssignmentsAsync(stack.WorkspaceId)).Should().ContainSingle().Which.CustomRoleId.Should().Be(second.Id);
    }

    [Theory]
    [InlineData(WorkspaceRole.Admin)]
    [InlineData(WorkspaceRole.Member)]
    [InlineData(WorkspaceRole.Guest)]
    public async Task AssignAndRemove_ByAnyoneButTheWorkspaceOwner_AreForbidden_AndChangeNothing(WorkspaceRole actorRole)
    {
        var stack = await _host.SeedWorkspaceAsync();
        var target = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "Target");
        var actor = await _host.AddMemberAsync(stack, actorRole, "Actor");
        using var owner = As(stack.AccountId, stack.OwnerId);
        using var asActor = As(stack.AccountId, actor);
        var role = await SendRoleAsync(owner, Create());

        await RefusedAsync<ForbiddenException>(() => OrgTreeTestHost.SendIdempotentAsync(
            asActor, new AssignCustomRoleCommand(stack.WorkspaceId, target, role.Id)));
        (await AssignmentsAsync(stack.WorkspaceId)).Should().BeEmpty();

        await OrgTreeTestHost.SendIdempotentAsync(owner, new AssignCustomRoleCommand(stack.WorkspaceId, target, role.Id));
        await RefusedAsync<ForbiddenException>(() => OrgTreeTestHost.SendIdempotentAsync(
            asActor, new RemoveCustomRoleAssignmentCommand(stack.WorkspaceId, target)));
        (await AssignmentsAsync(stack.WorkspaceId)).Should().ContainSingle();
    }

    [Fact]
    public async Task Assign_ByAnAccountMemberOutsideTheWorkspace_AnswersTheSameAsAMadeUpWorkspace()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var target = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "Target");
        var outsider = await _host.AddOutsiderAsync(stack);
        using var owner = As(stack.AccountId, stack.OwnerId);
        using var asOutsider = As(stack.AccountId, outsider);
        var role = await SendRoleAsync(owner, Create());

        var real = await Record(() => OrgTreeTestHost.SendIdempotentAsync(asOutsider, new AssignCustomRoleCommand(stack.WorkspaceId, target, role.Id)));
        var unknownId = Guid.NewGuid();
        var madeUp = await Record(() => OrgTreeTestHost.SendIdempotentAsync(asOutsider, new AssignCustomRoleCommand(unknownId, target, role.Id)));

        real.Should().BeOfType<NotFoundException>();
        madeUp.GetType().Should().Be(real.GetType());
        real.Message.Replace(stack.WorkspaceId.ToString(), "<id>").Should().Be(madeUp.Message.Replace(unknownId.ToString(), "<id>"));
        (await AssignmentsAsync(stack.WorkspaceId)).Should().BeEmpty();

        static async Task<Exception> Record(Func<Task> act)
        {
            try { await act(); }
            catch (Exception ex) { return ex; }
            throw new InvalidOperationException("The request was expected to be refused.");
        }
    }

    [Fact]
    public async Task Assign_RefusesARoleOfAnotherAccount_AnUnknownMember_AMemberOfAnotherWorkspace_AndAnOwnerTarget()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var other = await _host.SeedWorkspaceAsync();
        var member = await _host.AddMemberAsync(stack, WorkspaceRole.Member);
        var strangerHere = await _host.AddMemberAsync(other, WorkspaceRole.Member, "Elsewhere");
        using var owner = As(stack.AccountId, stack.OwnerId);
        using var otherOwner = As(other.AccountId, other.OwnerId);
        var role = await SendRoleAsync(owner, Create());
        var foreignRole = await SendRoleAsync(otherOwner, Create("Foreign"));

        await RefusedAsync<NotFoundException>(() => OrgTreeTestHost.SendIdempotentAsync(
            owner, new AssignCustomRoleCommand(stack.WorkspaceId, member, foreignRole.Id)));
        await RefusedAsync<NotFoundException>(() => OrgTreeTestHost.SendIdempotentAsync(
            owner, new AssignCustomRoleCommand(stack.WorkspaceId, member, Guid.NewGuid())));
        await RefusedAsync<NotFoundException>(() => OrgTreeTestHost.SendIdempotentAsync(
            owner, new AssignCustomRoleCommand(stack.WorkspaceId, Guid.NewGuid(), role.Id)));
        await RefusedAsync<NotFoundException>(() => OrgTreeTestHost.SendIdempotentAsync(
            owner, new AssignCustomRoleCommand(stack.WorkspaceId, strangerHere, role.Id)));
        var ownerTarget = await RefusedAsync<DomainBusinessRuleException>(() => OrgTreeTestHost.SendIdempotentAsync(
            owner, new AssignCustomRoleCommand(stack.WorkspaceId, stack.OwnerId, role.Id)));
        ownerTarget.RuleCode.Should().Be(GovernanceRuleCodes.Governance_Role_OwnerCannotHoldRole);

        (await AssignmentsAsync(stack.WorkspaceId)).Should().BeEmpty();
        (await AssignmentsAsync(other.WorkspaceId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Assign_ToASuspendedOrRemovedMember_IsNotFound()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var gone = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "Gone");
        using var owner = As(stack.AccountId, stack.OwnerId);
        var role = await SendRoleAsync(owner, Create());
        await _host.WithSystemContextAsync(async seed =>
            (await seed.WorkspaceMembers.SingleAsync(m => m.WorkspaceId == stack.WorkspaceId && m.UserId == gone)).Remove(2, stack.OwnerId, OrgTreeTestHost.BaseTime));

        await RefusedAsync<NotFoundException>(() => OrgTreeTestHost.SendIdempotentAsync(
            owner, new AssignCustomRoleCommand(stack.WorkspaceId, gone, role.Id)));

        (await AssignmentsAsync(stack.WorkspaceId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Assign_ToAGuestAMemberBasedRole_NeedsAFreeSeat_AGuestBasedRoleDoesNot()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var guest = await _host.AddMemberAsync(stack, WorkspaceRole.Guest);
        using var owner = As(stack.AccountId, stack.OwnerId);
        var memberBased = await SendRoleAsync(owner, Create("Member based"));
        var guestBased = await SendRoleAsync(owner, Create("Guest based", "Guest", removed: ["UpdateItem"]));
        _seatFree = false;
        using var noSeat = As(stack.AccountId, stack.OwnerId);

        var refused = await RefusedAsync<DomainBusinessRuleException>(() => OrgTreeTestHost.SendIdempotentAsync(
            noSeat, new AssignCustomRoleCommand(stack.WorkspaceId, guest, memberBased.Id)));
        refused.RuleCode.Should().Be(GovernanceRuleCodes.Governance_Role_NoSeat);
        (await AssignmentsAsync(stack.WorkspaceId)).Should().BeEmpty();

        await OrgTreeTestHost.SendIdempotentAsync(noSeat, new AssignCustomRoleCommand(stack.WorkspaceId, guest, guestBased.Id));
        (await AssignmentsAsync(stack.WorkspaceId)).Should().ContainSingle();
    }

    [Fact]
    public async Task Assign_WhenThePlanHasNoCustomRoles_IsRefused_ButRemovalStaysAllowed()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var member = await _host.AddMemberAsync(stack, WorkspaceRole.Member);
        using var owner = As(stack.AccountId, stack.OwnerId);
        var role = await SendRoleAsync(owner, Create());
        await OrgTreeTestHost.SendIdempotentAsync(owner, new AssignCustomRoleCommand(stack.WorkspaceId, member, role.Id));
        var other = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "Other");
        _enterprise = false;
        using var downgraded = As(stack.AccountId, stack.OwnerId);

        await RefusedAsync<ForbiddenException>(() => OrgTreeTestHost.SendIdempotentAsync(
            downgraded, new AssignCustomRoleCommand(stack.WorkspaceId, other, role.Id)));
        (await AssignmentsAsync(stack.WorkspaceId)).Should().ContainSingle().Which.MemberId.Should().Be(member);

        await OrgTreeTestHost.SendIdempotentAsync(downgraded, new RemoveCustomRoleAssignmentCommand(stack.WorkspaceId, member));
        (await AssignmentsAsync(stack.WorkspaceId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Remove_WhenNothingIsHeld_IsANoOp_AndRecordsNothing()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var member = await _host.AddMemberAsync(stack, WorkspaceRole.Member);
        using var owner = As(stack.AccountId, stack.OwnerId);

        await OrgTreeTestHost.SendIdempotentAsync(owner, new RemoveCustomRoleAssignmentCommand(stack.WorkspaceId, member));

        (await ChangesAsync(stack.AccountId)).Should().Be(0);
        _signal.Verify(s => s.WorkspacePerson(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    // ── UC-GOV-B03: Owner-only actions stay Owner-only ──────────────────────

    [Fact]
    public async Task OwnerOnlyActions_AreForbiddenForAnAdmin_AndNothingChanges()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var admin = await _host.AddMemberAsync(stack, WorkspaceRole.Admin, "Admin");
        var member = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "Member");
        using var asAdmin = As(stack.AccountId, admin);
        var memberVersion = await _host.ReadAsync(c => c.WorkspaceMembers.Where(m => m.WorkspaceId == stack.WorkspaceId && m.UserId == member).Select(m => m.Version).SingleAsync());
        var workspaceVersion = await _host.ReadAsync(c => c.Workspaces.IgnoreQueryFilters().Where(w => w.Id == stack.WorkspaceId).Select(w => w.Version).SingleAsync());

        await RefusedAsync<ForbiddenException>(() => OrgTreeTestHost.SendAsync(
            asAdmin, new Notrelix.Application.Features.Workspaces.Members.Commands.UpdateMemberRole.UpdateMemberRoleCommand(stack.WorkspaceId, member, WorkspaceRole.Admin, memberVersion)));
        await RefusedAsync<ForbiddenException>(() => OrgTreeTestHost.SendAsync(
            asAdmin, new Notrelix.Application.Features.Workspaces.Workspaces.Commands.ArchiveWorkspace.ArchiveWorkspaceCommand(stack.WorkspaceId, workspaceVersion)));
        await RefusedAsync<ForbiddenException>(() => OrgTreeTestHost.SendAsync(
            asAdmin, new Notrelix.Application.Features.Workspaces.Workspaces.Commands.DeleteWorkspace.DeleteWorkspaceCommand(stack.WorkspaceId, workspaceVersion)));

        (await _host.ReadAsync(c => c.WorkspaceMembers.SingleAsync(m => m.WorkspaceId == stack.WorkspaceId && m.UserId == member))).Role.Should().Be(WorkspaceRole.Member);
        var workspace = await _host.ReadAsync(c => c.Workspaces.IgnoreQueryFilters().SingleAsync(w => w.Id == stack.WorkspaceId));
        workspace.Version.Should().Be(workspaceVersion);
        workspace.Status.Should().Be(Notrelix.Domain.Workspaces.Workspaces.WorkspaceStatus.Active);
    }

    // ── UC-GOV-B04 / B05: a Guest stays inside what was shared, and never above Viewer ──

    [Fact]
    public async Task AGuest_ListsOnlySharedBoards_AndReadsAnUnsharedOneAsMissing()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var guest = await _host.AddMemberAsync(stack, WorkspaceRole.Guest, "Guest");
        var shared = await _host.SeedBoardAsync(stack, "Shared");
        var hidden = await _host.SeedBoardAsync(stack, "Hidden");
        await _host.SeedResourcePermissionAsync(stack, "work-management.board", shared, PermissionSubjectType.User, guest, PermissionLevel.Viewer);
        using var asGuest = As(stack.AccountId, guest);

        var listed = await OrgTreeTestHost.QueryAsync(asGuest, new Notrelix.Application.Features.WorkManagement.Boards.Queries.GetBoards.GetBoardsQuery(stack.WorkspaceId));
        listed.Select(b => b.Id).Should().Equal(shared);

        (await OrgTreeTestHost.QueryAsync(asGuest, new Notrelix.Application.Features.WorkManagement.Boards.Queries.GetBoard.GetBoardQuery(shared))).Id.Should().Be(shared);
        await RefusedAsync<NotFoundException>(() => OrgTreeTestHost.SendAsync(
            asGuest, new Notrelix.Application.Features.WorkManagement.Boards.Queries.GetBoard.GetBoardQuery(hidden)));
    }

    [Fact]
    public async Task AGuest_HoldingAManagerEntry_CannotChangeTheBoardSettings()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var guest = await _host.AddMemberAsync(stack, WorkspaceRole.Guest, "Guest");
        var board = await _host.SeedBoardAsync(stack, "Shared");
        await _host.SeedResourcePermissionAsync(stack, "work-management.board", board, PermissionSubjectType.User, guest, PermissionLevel.Manager);
        var version = await _host.ReadAsync(c => c.Boards.IgnoreQueryFilters().Where(b => b.Id == board).Select(b => b.Version).SingleAsync());
        using var asGuest = As(stack.AccountId, guest);

        await RefusedAsync<ForbiddenException>(() => OrgTreeTestHost.SendIdempotentAsync(
            asGuest, new Notrelix.Application.Features.WorkManagement.Boards.Commands.UpdateBoard.UpdateBoardCommand(board, "Renamed by a guest", null, null, null, version)));

        (await _host.ReadAsync(c => c.Boards.IgnoreQueryFilters().SingleAsync(b => b.Id == board))).Title.Should().Be("Shared");
    }

    // ── UC-GOV-C06: lists ───────────────────────────────────────────────────

    [Fact]
    public async Task ListCustomRoles_ShowsOnlyTheCallersAccount_AndAMemberCannotRead()
    {
        var mine = await _host.SeedWorkspaceAsync();
        var theirs = await _host.SeedWorkspaceAsync();
        var member = await _host.AddMemberAsync(mine, WorkspaceRole.Member);
        using var asMine = As(mine.AccountId, mine.OwnerId);
        using var asTheirs = As(theirs.AccountId, theirs.OwnerId);
        using var asMember = As(mine.AccountId, member);
        await SendRoleAsync(asMine, Create("Mine"));
        await SendRoleAsync(asTheirs, Create("Theirs"));

        (await OrgTreeTestHost.QueryAsync(asMine, new ListCustomRolesQuery())).Roles.Select(r => r.Name).Should().Equal("Mine");
        (await OrgTreeTestHost.QueryAsync(asTheirs, new ListCustomRolesQuery())).Roles.Select(r => r.Name).Should().Equal("Theirs");
        await RefusedAsync<ForbiddenException>(() => OrgTreeTestHost.SendAsync(asMember, new ListCustomRolesQuery()));
    }

    [Fact]
    public async Task ListWorkspaceRoles_AdminReadsBuiltInAndCustom_MemberAndGuestAreForbidden()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var admin = await _host.AddMemberAsync(stack, WorkspaceRole.Admin, "Admin");
        var member = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "Member");
        var guest = await _host.AddMemberAsync(stack, WorkspaceRole.Guest, "Guest");
        using var owner = As(stack.AccountId, stack.OwnerId);
        var role = await SendRoleAsync(owner, Create());
        await OrgTreeTestHost.SendIdempotentAsync(owner, new AssignCustomRoleCommand(stack.WorkspaceId, member, role.Id));

        using var asAdmin = As(stack.AccountId, admin);
        var roles = await OrgTreeTestHost.QueryAsync(asAdmin, new ListWorkspaceRolesQuery(stack.WorkspaceId));

        roles.Roles.Where(r => r.Kind == "BuiltIn").Select(r => r.Key).Should().Equal("Owner", "Admin", "Member", "Guest");
        var custom = roles.Roles.Single(r => r.Kind == "Custom");
        custom.MemberCount.Should().Be(1);
        custom.HolderUserIds.Should().Equal(member);
        roles.CustomRolesEnabled.Should().BeTrue();
        foreach (var person in new[] { member, guest })
        {
            using var asPerson = As(stack.AccountId, person);
            await RefusedAsync<ForbiddenException>(() => OrgTreeTestHost.SendAsync(asPerson, new ListWorkspaceRolesQuery(stack.WorkspaceId)));
        }
    }

    [Fact]
    public async Task ListWorkspaceRoles_OfAnotherAccountsWorkspace_IsNotFound_AndNamesNoRole()
    {
        var mine = await _host.SeedWorkspaceAsync();
        var theirs = await _host.SeedWorkspaceAsync();
        using var asTheirs = As(theirs.AccountId, theirs.OwnerId);
        await SendRoleAsync(asTheirs, Create("Theirs"));
        using var asMine = As(mine.AccountId, mine.OwnerId);

        var act = () => OrgTreeTestHost.SendAsync(asMine, new ListWorkspaceRolesQuery(theirs.WorkspaceId));

        await act.Should().ThrowAsync<NotFoundException>();
    }
}
