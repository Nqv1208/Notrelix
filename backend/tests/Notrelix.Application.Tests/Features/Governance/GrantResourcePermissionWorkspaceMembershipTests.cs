using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Features.Governance.Abstractions;
using Notrelix.Application.Features.Governance.Public.Access;
using Notrelix.Application.Features.Governance.ResourcePermissions.Commands.GrantResourcePermission;
using Notrelix.Application.Features.Workspaces.Public.Teams;

namespace Notrelix.Application.Tests.Features.Governance;

public class GrantResourcePermissionWorkspaceMembershipTests
{
    [Fact]
    public async Task Handle_UserSubjectOutsideWorkspace_IsRejectedBeforeAnyWrite()
    {
        var workspaceId = Guid.CreateVersion7();
        var accountId = Guid.CreateVersion7();
        var context = new Mock<IGovernanceDbContext>(MockBehavior.Strict);
        var requestContext = new Mock<ICurrentRequestContext>();
        requestContext.Setup(r => r.RequireWorkspaceId()).Returns(workspaceId);
        requestContext.Setup(r => r.RequireAccountId()).Returns(accountId);
        requestContext.Setup(r => r.UserId).Returns(Guid.CreateVersion7());
        var access = new Mock<IWorkspaceAccessResolver>();
        access.Setup(r => r.ResolveAsync(workspaceId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WorkspaceAccessSnapshot(accountId, workspaceId, Guid.Empty, CanAccess: false, IsWorkspaceActive: true));

        var handler = new GrantResourcePermissionCommandHandler(
            context.Object,
            requestContext.Object,
            new Mock<IDateTimeProvider>().Object,
            new Mock<IAuditService>().Object,
            new Mock<IResourceAccessChangeRecorder>().Object,
            access.Object,
            new Mock<Notrelix.Application.Features.Governance.Public.Access.IBoardSharingSummary>().Object,
            new Mock<Notrelix.Application.Features.WorkManagement.Public.BoardAccess.IBoardAccessSubjectFacts>().Object,
            new Mock<Notrelix.Application.Common.Realtime.IAccessChangeSignal>().Object,
            new Mock<ITeamMembershipFacts>().Object);

        var command = new GrantResourcePermissionCommand(
            "work-management.board", Guid.CreateVersion7(), "User", Guid.CreateVersion7(), "Viewer");

        await handler.Invoking(h => h.Handle(command, CancellationToken.None))
            .Should().ThrowAsync<Domain.Common.Exceptions.BusinessRuleException>();
        context.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Handle_TeamSubjectThatIsNotAnActiveTeamOfThisWorkspace_IsRejectedBeforeAnyWrite()
    {
        // A foreign Workspace's Team, an archived Team and an unknown id all read as "not an active Team here".
        var workspaceId = Guid.CreateVersion7();
        var accountId = Guid.CreateVersion7();
        var teamId = Guid.CreateVersion7();
        var context = new Mock<IGovernanceDbContext>(MockBehavior.Strict);
        var requestContext = new Mock<ICurrentRequestContext>();
        requestContext.Setup(r => r.RequireWorkspaceId()).Returns(workspaceId);
        requestContext.Setup(r => r.RequireAccountId()).Returns(accountId);
        requestContext.Setup(r => r.UserId).Returns(Guid.CreateVersion7());
        var teams = new Mock<ITeamMembershipFacts>();
        teams.Setup(t => t.ActiveTeamIdsAsync(workspaceId, It.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(teamId)), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var handler = new GrantResourcePermissionCommandHandler(
            context.Object,
            requestContext.Object,
            new Mock<IDateTimeProvider>().Object,
            new Mock<IAuditService>().Object,
            new Mock<IResourceAccessChangeRecorder>().Object,
            new Mock<IWorkspaceAccessResolver>().Object,
            new Mock<Notrelix.Application.Features.Governance.Public.Access.IBoardSharingSummary>().Object,
            new Mock<Notrelix.Application.Features.WorkManagement.Public.BoardAccess.IBoardAccessSubjectFacts>().Object,
            new Mock<Notrelix.Application.Common.Realtime.IAccessChangeSignal>().Object,
            teams.Object);

        var command = new GrantResourcePermissionCommand(
            "work-management.board", Guid.CreateVersion7(), "Team", teamId, "Editor");

        await handler.Invoking(h => h.Handle(command, CancellationToken.None))
            .Should().ThrowAsync<Domain.Common.Exceptions.BusinessRuleException>();
        context.VerifyNoOtherCalls();
    }
}
