using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Common.Messaging;
using Notrelix.Application.Common.Realtime;
using Notrelix.Application.Features.Governance.Abstractions;
using Notrelix.Application.Features.Governance.Roles;
using Notrelix.Application.Features.Governance.Roles.Commands.ArchiveCustomRole;
using Notrelix.Application.Tests.Features.Collaboration;
using Notrelix.Domain.Governance;
using Notrelix.Domain.Governance.Roles;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Tests.Features.Governance;

/// <summary>Archiving a held role sends its holders to another role or back to their built-in role.</summary>
public class ArchiveCustomRoleHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    private readonly Guid _accountId = Guid.CreateVersion7();
    private readonly Guid _ownerId = Guid.CreateVersion7();
    private readonly Guid _workspaceId = Guid.CreateVersion7();
    private readonly List<CustomRole> _roles = [];
    private readonly List<MemberRoleAssignment> _assignments = [];
    private readonly List<CustomRoleChange> _changes = [];

    private ArchiveCustomRoleCommandHandler CreateSut()
    {
        var context = new Mock<IGovernanceDbContext>();
        context.Setup(c => c.CustomRoles).Returns(TestDbSet.Create(_roles).Object);
        context.Setup(c => c.MemberRoleAssignments).Returns(TestDbSet.Create(_assignments).Object);
        context.Setup(c => c.CustomRoleChanges).Returns(TestDbSet.Create(_changes).Object);
        var request = new Mock<ICurrentRequestContext>();
        request.Setup(r => r.RequireAccountId()).Returns(_accountId);
        request.Setup(r => r.UserId).Returns(_ownerId);
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(Now);
        var recorder = new CustomRoleChangeRecorder(
            context.Object, request.Object, clock.Object,
            new Mock<IIntegrationEventCollector>().Object, new Mock<IAuditService>().Object);
        return new ArchiveCustomRoleCommandHandler(
            context.Object, request.Object, clock.Object, recorder, new Mock<IAccessChangeSignal>().Object,
            Mock.Of<Notrelix.Application.Features.Accounts.Public.Membership.IAccountMembershipFacts>());
    }

    private CustomRole Role(string name, CustomRoleBase baseRole = CustomRoleBase.Member)
    {
        var role = CustomRole.Create(_accountId, name, null, baseRole, ["ReadAudit"], [], _ownerId, Now.AddDays(-1));
        _roles.Add(role);
        return role;
    }

    private void Hold(CustomRole role, int people)
    {
        for (var i = 0; i < people; i++)
            _assignments.Add(MemberRoleAssignment.Create(_accountId, _workspaceId, Guid.CreateVersion7(), role.Id, Now.AddHours(-1)));
    }

    [Fact]
    public async Task MoveToBase_ReleasesEveryHolder_AndArchives()
    {
        var audit = Role("Kiểm toán nội bộ");
        Hold(audit, 3);

        var result = await CreateSut().Handle(
            new ArchiveCustomRoleCommand(audit.Id, audit.Version, null, MoveToBase: true), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        audit.Status.Should().Be(CustomRoleStatus.Archived);
        _assignments.Should().BeEmpty();
        _changes.Should().ContainSingle().Which.Kind.Should().Be("Archived");
    }

    [Fact]
    public async Task MoveToRole_MovesEveryHolder()
    {
        var audit = Role("Kiểm toán nội bộ");
        var staffing = Role("Điều phối nhân sự");
        Hold(audit, 2);

        var result = await CreateSut().Handle(
            new ArchiveCustomRoleCommand(audit.Id, audit.Version, staffing.Id), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        _assignments.Should().HaveCount(2).And.OnlyContain(a => a.CustomRoleId == staffing.Id);
    }

    [Fact]
    public async Task BothDestinations_AreRefused_AndNothingMoves()
    {
        var audit = Role("Kiểm toán nội bộ");
        var staffing = Role("Điều phối nhân sự");
        Hold(audit, 1);

        var act = () => CreateSut().Handle(
            new ArchiveCustomRoleCommand(audit.Id, audit.Version, staffing.Id, MoveToBase: true), CancellationToken.None);

        (await act.Should().ThrowAsync<DomainBusinessRuleException>())
            .Which.RuleCode.Should().Be(GovernanceRuleCodes.Governance_Role_ArchiveTargetInvalid);
        audit.Status.Should().Be(CustomRoleStatus.Active);
        _assignments.Should().ContainSingle().Which.CustomRoleId.Should().Be(audit.Id);
    }

    [Fact]
    public async Task AHeldRole_WithoutADestination_IsRefused()
    {
        var audit = Role("Kiểm toán nội bộ");
        Hold(audit, 1);

        var act = () => CreateSut().Handle(
            new ArchiveCustomRoleCommand(audit.Id, audit.Version, null), CancellationToken.None);

        (await act.Should().ThrowAsync<DomainBusinessRuleException>())
            .Which.RuleCode.Should().Be(GovernanceRuleCodes.Governance_Role_ArchiveNeedsTarget);
    }

    [Fact]
    public async Task AnUnheldRole_ArchivesWithoutADestination()
    {
        var audit = Role("Trưởng nhóm dự án");

        var result = await CreateSut().Handle(
            new ArchiveCustomRoleCommand(audit.Id, audit.Version, null), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        audit.Status.Should().Be(CustomRoleStatus.Archived);
    }
}
