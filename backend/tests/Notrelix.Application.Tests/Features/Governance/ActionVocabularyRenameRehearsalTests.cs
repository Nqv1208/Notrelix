using Notrelix.Application.Common.Models;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Governance;

/// <summary>
/// UC-GOV-I03: rehearsal of renaming a <see cref="PermissionAction"/> (Lead decision L18). A custom role stores action
/// names as text, so after a rename a stored old name matches no action. The engine never throws on it, but a stale
/// "removed" name stops removing and a stale "added" name stops adding: the rename must rewrite the stored names in the
/// same change (expand, migrate, contract), and once rewritten the decision is the one before the rename. The pinned-name
/// test in the Architecture project is what forces that rewrite; this proves why and what "evaluates again" means.
/// </summary>
public sealed class ActionVocabularyRenameRehearsalTests
{
    private const string OldName = "ManageAutomationRules"; // a name this action had before an imagined rename
    private static readonly string NewName = nameof(PermissionAction.ManageAutomation);
    private static readonly Dictionary<string, string> Migration = new() { [OldName] = NewName };

    private static IReadOnlySet<string> Rewrite(IEnumerable<string> stored) =>
        stored.Select(name => Migration.GetValueOrDefault(name, name)).ToHashSet();

    [Fact]
    public void ARemovedNameThatIsNotAnActionAnyMore_RemovesNothing_AndRewritingItRestoresTheRemoval()
    {
        var before = Allowed("Admin", Role("Admin", removed: [NewName]));
        var stale = Allowed("Admin", Role("Admin", removed: [OldName]));
        var migrated = Allowed("Admin", Role("Admin", removed: Rewrite([OldName])));

        before.Should().BeFalse("the role removed the action before the rename");
        stale.Should().BeTrue("a stale stored name matches no action: this is why the rename needs its data migration");
        migrated.Should().Be(before, "after the data migration the old row evaluates as it did");
    }

    [Fact]
    public void AnAddedNameThatIsNotAnActionAnyMore_GrantsNothing_AndRewritingItRestoresTheGrant()
    {
        var before = Allowed("Member", Role("Member", added: [NewName]));
        var stale = Allowed("Member", Role("Member", added: [OldName]));
        var migrated = Allowed("Member", Role("Member", added: Rewrite([OldName])));

        before.Should().BeTrue("the role added the action before the rename");
        stale.Should().BeFalse("a stale stored name never grants (it fails closed)");
        migrated.Should().Be(before);
    }

    private static AccessCustomRole Role(string baseRole, IEnumerable<string>? added = null, IEnumerable<string>? removed = null) =>
        new(Guid.NewGuid(), baseRole, (added ?? []).ToHashSet(), (removed ?? []).ToHashSet());

    private static bool Allowed(string baseRole, AccessCustomRole role)
    {
        var workspaceId = Guid.NewGuid();
        var request = new RenameProbe(
            workspaceId, PermissionAction.ManageAutomation,
            ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), workspaceId, workspaceId));
        var descriptor = RequestDescriptorValidator.Create(typeof(RenameProbe)) with { Scope = ApplicationScopeKind.Workspace };
        var snapshot = new ExecutionContextSnapshot(
            Guid.NewGuid(), Guid.NewGuid(), workspaceId, null, ApplicationPrincipalKind.Authenticated,
            ApplicationScopeKind.Workspace, Guid.NewGuid().ToString("D"));
        var facts = new AccessFacts(
            UserExists: true, EmailVerified: true, AccountExists: true, AccountMemberRole: "Owner",
            WorkspaceExists: true, WorkspaceMemberRole: baseRole, ResourceExists: true, ResourceAudience: null,
            ResourceMemberRole: null, HasExplicitResourcePermission: false, PermissionRules: [],
            SubscriptionRequirementSatisfied: false, FeatureEnabled: false, ActiveResourcePermissionRank: null,
            TargetPermissionRank: null)
        {
            CustomRole = role,
        };

        return new AccessPolicyEngine().Evaluate(descriptor, snapshot, facts, request).Kind == AccessDecisionKind.Allowed;
    }

    public sealed record RenameProbe(Guid WorkspaceId, PermissionAction Action, ResourceRef Resource)
        : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission;
}
