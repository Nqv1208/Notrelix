using Notrelix.Application.Features.Governance.Abstractions;
using Notrelix.Application.Features.Governance.Roles.Queries.GetCustomRoleUsage;
using Notrelix.Application.Tests.Features.Collaboration;
using Notrelix.Domain.Governance.Roles;

namespace Notrelix.Application.Tests.Features.Governance;

/// <summary>The workspaces of the Account that use a custom role, with the people holding it in each.</summary>
public class GetCustomRoleUsageHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    private readonly Guid _accountId = Guid.CreateVersion7();
    private readonly Guid _ownerId = Guid.CreateVersion7();
    private readonly Guid _group = Guid.CreateVersion7();
    private readonly Guid _danang = Guid.CreateVersion7();
    private readonly Guid _lan = Guid.CreateVersion7();
    private readonly Guid _dang = Guid.CreateVersion7();
    private readonly Guid _huong = Guid.CreateVersion7();
    private readonly List<CustomRole> _roles = [];
    private readonly List<MemberRoleAssignment> _assignments = [];

    private GetCustomRoleUsageQueryHandler CreateSut()
    {
        var context = new Mock<IGovernanceDbContext>();
        context.Setup(c => c.CustomRoles).Returns(TestDbSet.Create(_roles).Object);
        context.Setup(c => c.MemberRoleAssignments).Returns(TestDbSet.Create(_assignments).Object);
        var request = new Mock<ICurrentRequestContext>();
        request.Setup(r => r.RequireAccountId()).Returns(_accountId);
        var actors = new Mock<IActorLookupService>();
        actors.Setup(a => a.FindManyAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new ActorSnapshot(_lan, "Phạm Thị Lan", null),
                new ActorSnapshot(_dang, "Vũ Hải Đăng", null),
                new ActorSnapshot(_huong, "Đỗ Thanh Hương", null),
            ]);
        return new GetCustomRoleUsageQueryHandler(context.Object, request.Object, actors.Object);
    }

    private CustomRole Role(Guid accountId)
    {
        var role = CustomRole.Create(accountId, "Kiểm toán nội bộ", null, CustomRoleBase.Member, ["ReadAudit"], [], _ownerId, Now);
        _roles.Add(role);
        return role;
    }

    [Fact]
    public async Task GroupsHoldersByWorkspace_BusiestFirst_WithNames()
    {
        var role = Role(_accountId);
        var other = Role(_accountId);
        _assignments.Add(MemberRoleAssignment.Create(_accountId, _danang, _huong, role.Id, Now));
        _assignments.Add(MemberRoleAssignment.Create(_accountId, _group, _lan, role.Id, Now));
        _assignments.Add(MemberRoleAssignment.Create(_accountId, _group, _dang, role.Id, Now));
        _assignments.Add(MemberRoleAssignment.Create(_accountId, _group, _ownerId, other.Id, Now));

        var result = await CreateSut().Handle(new GetCustomRoleUsageQuery(role.Id), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        var usage = result.Data!;
        usage.Workspaces.Select(w => w.WorkspaceId).Should().Equal(_group, _danang);
        usage.Workspaces[0].Holders.Select(h => h.Name).Should().BeEquivalentTo(["Phạm Thị Lan", "Vũ Hải Đăng"]);
        usage.Workspaces[1].Holders.Should().ContainSingle().Which.Name.Should().Be("Đỗ Thanh Hương");
    }

    [Fact]
    public async Task ARoleOfAnotherAccount_IsNotFound()
    {
        var foreign = Role(Guid.CreateVersion7());

        var act = () => CreateSut().Handle(new GetCustomRoleUsageQuery(foreign.Id), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task AnUnheldRole_HasNoWorkspaces()
    {
        var role = Role(_accountId);

        var result = await CreateSut().Handle(new GetCustomRoleUsageQuery(role.Id), CancellationToken.None);

        result.Data!.Workspaces.Should().BeEmpty();
    }
}
