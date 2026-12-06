using Notrelix.Application.Features.Collaboration.Comments.Commands.UpdateComment;
using Notrelix.Application.Features.Collaboration.Comments.Services;
using Notrelix.Application.Features.WorkManagement.Public.ItemNotifications;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Collaboration;

/// <summary>
/// Who holds the comment moderator permission (owner decision 2026-12-06): the workspace Owner and Admin, and the Manager
/// of the board or page the comment belongs to. A Member, Commenter, Viewer or Guest does not, and a Guest with a Manager
/// grant still does not. Decided from the access facts exactly as the pipeline decides a request on that target.
/// </summary>
public class CommentTargetAccessModeratorTests
{
    private static readonly ResourceRef Page = ResourceRef.Create(ResourceKind.Create("documents.page"), Guid.CreateVersion7());
    private static readonly ResourceRef Item = ResourceRef.Create(ResourceKind.Create("work-management.board-item"), Guid.CreateVersion7());

    private static bool ManagerPolicyAllows;

    private static async Task<bool> Moderate(string? role, bool manager, ResourceRef target, AccessCustomRole? custom = null)
    {
        ManagerPolicyAllows = manager;
        var facts = new AccessFacts(true, true, true, "Member", true, role, true, null, null, false, [], true, true, null, null) { CustomRole = custom };
        var descriptors = new Mock<IRequestDescriptorRegistry>();
        descriptors.Setup(d => d.GetRequired(It.IsAny<Type>())).Returns(RequestDescriptorValidator.Create(typeof(UpdateCommentCommand)));
        var factsProvider = new Mock<IAccessFactsProvider>();
        factsProvider.Setup(f => f.ResolveAsync(It.IsAny<RequestDescriptor>(), It.IsAny<ExecutionContextSnapshot>(), It.IsAny<object>(), It.IsAny<CancellationToken>())).ReturnsAsync(facts);
        var policy = new Mock<IAccessPolicyEvaluator>();
        PermissionAction? asked = null;
        policy.Setup(p => p.Evaluate(It.IsAny<RequestDescriptor>(), It.IsAny<ExecutionContextSnapshot>(), It.IsAny<AccessFacts>(), It.IsAny<object>()))
            .Returns((RequestDescriptor _, ExecutionContextSnapshot _, AccessFacts _, object probe) =>
            {
                asked = ((IRequirePermission)probe).Action;
                return ManagerPolicyAllows ? AccessDecision.Allow() : AccessDecision.Deny(AccessDecisionKind.Forbidden, "no");
            });
        var context = new Mock<IExecutionContextReader>();
        context.Setup(c => c.Snapshot).Returns(new ExecutionContextSnapshot(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, ApplicationPrincipalKind.Authenticated, ApplicationScopeKind.Resource, Guid.NewGuid().ToString("D")));
        var items = new Mock<IWorkItemNotificationFacts>();
        items.Setup(i => i.FindAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync(new WorkItemNotificationFacts(Guid.NewGuid(), "Task", false, null));

        var access = new CommentTargetAccess(descriptors.Object, factsProvider.Object, policy.Object, context.Object, items.Object);
        var result = await access.HasAsync(target, CommentTargetRight.Moderate, default);
        asked?.Should().Be(target.Kind.Value == "documents.page" ? PermissionAction.ManagePagePermission : PermissionAction.ManageBoard);
        return result;
    }

    [Theory]
    [InlineData("Owner", false, true)]
    [InlineData("Admin", false, true)]
    [InlineData("Member", false, false)]
    [InlineData("Member", true, true)]
    [InlineData("Guest", false, false)]
    [InlineData("Guest", true, false)]
    [InlineData(null, false, false)]
    public async Task OnAPage_OwnerAndAdminHoldIt_AMemberOnlyAsPageManager_AGuestNever(string? role, bool manager, bool expected) =>
        (await Moderate(role, manager, Page)).Should().Be(expected);

    [Theory]
    [InlineData("Owner", false, true)]
    [InlineData("Admin", false, true)]
    [InlineData("Member", false, false)]
    [InlineData("Member", true, true)]
    [InlineData("Guest", true, false)]
    public async Task OnABoardItem_OwnerAndAdminHoldIt_AMemberOnlyAsBoardManager_AGuestNever(string role, bool manager, bool expected) =>
        (await Moderate(role, manager, Item)).Should().Be(expected);
}
