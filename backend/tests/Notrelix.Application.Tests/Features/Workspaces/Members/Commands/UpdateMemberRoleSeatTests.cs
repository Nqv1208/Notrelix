using Notrelix.Application.Features.Billing.Public;
using Notrelix.Application.Features.Billing.Public.Seats;
using Notrelix.Application.Features.Workspaces.Members.Commands.UpdateMemberRole;
using Notrelix.Application.Features.Workspaces.Members.Services;
using Notrelix.Domain.Workspaces;
using DomainRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Tests.Features.Workspaces.Members.Commands;

/// <summary>
/// A role change between Guest and any other role takes a seat of the other kind, so it is decided like a new person: otherwise
/// people could join on the guest seats and be raised past the member limit one by one.
/// </summary>
public class UpdateMemberRoleSeatTests : WorkspaceHandlerTestBase
{
    private readonly Mock<IBillingSeatGate> _seatGate = new();
    private readonly Mock<IWorkspaceOwnerUpdateLocker> _locker = new();
    private readonly Guid _targetId = Guid.CreateVersion7();

    private UpdateMemberRoleCommandHandler CreateSut() => new(
        DbContextMock.Object, RequestContextMock.Object, DateTimeProviderMock.Object, GrantProjectionMock.Object, _locker.Object,
        Mock.Of<Notrelix.Application.Common.Realtime.IAccessChangeSignal>(),
        Mock.Of<Notrelix.Application.Common.Auditing.IAuditService>(), _seatGate.Object);

    private WorkspaceMember Arrange(WorkspaceRole role, BillingDecision? answer)
    {
        var workspace = CreateWorkspace(id: TestWorkspaceId);
        var target = CreateMember(role, _targetId);
        SetupWorkspaces(workspace);
        SetupMembers(CreateMember(WorkspaceRole.Owner), target);
        _locker.Setup(l => l.LockWorkspaceAsync(TestWorkspaceId, It.IsAny<CancellationToken>())).ReturnsAsync(workspace);
        if (answer is not null)
        {
            _seatGate.Setup(g => g.AdmitAsync(TestAccountId, TestWorkspaceId, _targetId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(answer);
        }

        return target;
    }

    private Task Change(WorkspaceMember target, WorkspaceRole to) =>
        CreateSut().Handle(new UpdateMemberRoleCommand(TestWorkspaceId, _targetId, to, target.Version), CancellationToken.None);

    [Theory]
    [InlineData(WorkspaceRole.Guest, WorkspaceRole.Member, false)]
    [InlineData(WorkspaceRole.Guest, WorkspaceRole.Admin, false)]
    [InlineData(WorkspaceRole.Member, WorkspaceRole.Guest, true)]
    public async Task ChangingTheKindOfSeat_AsksForTheNewKind(WorkspaceRole from, WorkspaceRole to, bool asGuest)
    {
        var target = Arrange(from, BillingDecision.Allowed);

        await Change(target, to);

        target.Role.Should().Be(to);
        _seatGate.Verify(g => g.AdmitAsync(TestAccountId, TestWorkspaceId, _targetId, asGuest, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(BillingRefusal.LimitReached, WorkspaceRuleCodes.Workspaces_Member_SeatUnavailable, BillingRefusalReasons.LimitReached)]
    [InlineData(BillingRefusal.NotIncluded, WorkspaceRuleCodes.Workspaces_Member_SeatUnavailable, BillingRefusalReasons.NotIncluded)]
    [InlineData(BillingRefusal.PaymentOverdue, WorkspaceRuleCodes.Workspaces_Member_SeatsOnHold, BillingRefusalReasons.OnHold)]
    public async Task RaisingAGuest_WhenNoMemberSeatIsFree_IsRefused_AndGrantsNothing(BillingRefusal refusal, string ruleCode, string reason)
    {
        var target = Arrange(WorkspaceRole.Guest, BillingDecision.Refused(refusal));

        var act = () => Change(target, WorkspaceRole.Member);

        var thrown = (await act.Should().ThrowAsync<DomainRuleException>()).Which;
        thrown.RuleCode.Should().Be(ruleCode);
        thrown.Details[BillingRefusalReasons.Member].Should().Be(reason);
        GrantProjectionMock.Verify(
            p => p.SyncWorkspaceMemberGrantAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<WorkspaceRole>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData(WorkspaceRole.Member, WorkspaceRole.Admin)]
    [InlineData(WorkspaceRole.Admin, WorkspaceRole.Member)]
    public async Task ChangingTheRoleWithinTheSameKindOfSeat_AsksNothing(WorkspaceRole from, WorkspaceRole to)
    {
        var target = Arrange(from, answer: null);

        await Change(target, to);

        target.Role.Should().Be(to);
        _seatGate.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task WhenBillingCannotAnswer_TheRoleChangeIsRefused_AndGrantsNothing()
    {
        var target = Arrange(WorkspaceRole.Guest, answer: null);
        _seatGate.Setup(g => g.AdmitAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new BillingUnavailableException());

        var act = () => Change(target, WorkspaceRole.Member);

        await act.Should().ThrowAsync<BillingUnavailableException>();
        GrantProjectionMock.Verify(
            p => p.SyncWorkspaceMemberGrantAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<WorkspaceRole>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
