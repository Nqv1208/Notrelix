using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Governance.Abstractions;
using Notrelix.Application.Features.Governance.Roles.Queries.ListWorkspaceRoles;
using Notrelix.Application.Tests.Features.Collaboration;
using Notrelix.Domain.Governance.Roles;

namespace Notrelix.Application.Tests.Features.Governance;

/// <summary>The workspace's roles, with the members holding each custom role here.</summary>
public class ListWorkspaceRolesHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    private readonly Guid _accountId = Guid.CreateVersion7();
    private readonly Guid _ownerId = Guid.CreateVersion7();
    private readonly Guid _workspaceId = Guid.CreateVersion7();
    private readonly List<CustomRole> _roles = [];
    private readonly List<MemberRoleAssignment> _assignments = [];
    private readonly Mock<IBillingCapabilityFacts> _billing = new();

    private ListWorkspaceRolesQueryHandler CreateSut()
    {
        var context = new Mock<IGovernanceDbContext>();
        context.Setup(c => c.CustomRoles).Returns(TestDbSet.Create(_roles).Object);
        context.Setup(c => c.MemberRoleAssignments).Returns(TestDbSet.Create(_assignments).Object);
        var request = new Mock<ICurrentRequestContext>();
        request.Setup(r => r.RequireAccountId()).Returns(_accountId);
        return new ListWorkspaceRolesQueryHandler(context.Object, request.Object, _billing.Object);
    }

    [Fact]
    public async Task ACustomRole_NamesItsHoldersInThisWorkspaceOnly()
    {
        var audit = CustomRole.Create(_accountId, "Kiểm toán nội bộ", null, CustomRoleBase.Member, ["ReadAudit"], [], _ownerId, Now);
        _roles.Add(audit);
        var lan = Guid.CreateVersion7();
        var dang = Guid.CreateVersion7();
        _assignments.Add(MemberRoleAssignment.Create(_accountId, _workspaceId, lan, audit.Id, Now));
        _assignments.Add(MemberRoleAssignment.Create(_accountId, _workspaceId, dang, audit.Id, Now));
        _assignments.Add(MemberRoleAssignment.Create(_accountId, Guid.CreateVersion7(), Guid.CreateVersion7(), audit.Id, Now));

        var result = await CreateSut().Handle(new ListWorkspaceRolesQuery(_workspaceId), CancellationToken.None);

        var roles = result.Data!.Roles;
        roles.Where(r => r.Kind == "BuiltIn").Should().OnlyContain(r => r.HolderUserIds.Count == 0);
        var custom = roles.Single(r => r.Kind == "Custom");
        custom.MemberCount.Should().Be(2);
        custom.HolderUserIds.Should().BeEquivalentTo([lan, dang]);
        result.Data.CustomRolesEnabled.Should().BeFalse("the plan gave no custom roles capability");
    }
}
