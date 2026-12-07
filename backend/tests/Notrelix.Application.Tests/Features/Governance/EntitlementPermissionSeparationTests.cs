using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Gates;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Governance;

/// <summary>
/// Entitlement (the plan) and permission (the role) are two separate gates and both must allow:
/// a plan never grants a right, and a right never creates entitlement.
/// </summary>
public sealed class EntitlementPermissionSeparationTests
{
    [Theory]
    [InlineData("Owner", true, true)]
    [InlineData("Owner", false, false)]
    [InlineData("Member", true, false)]
    [InlineData("Member", false, false)]
    public void Both_the_plan_and_the_role_must_allow(string role, bool planEntitled, bool allowed)
    {
        var decision = Evaluate(role, planEntitled);

        (decision.Kind == AccessDecisionKind.Allowed).Should().Be(allowed);
        if (!allowed)
        {
            decision.Kind.Should().Be(AccessDecisionKind.Forbidden);
        }
    }

    [Fact]
    public void An_entitled_plan_does_not_lift_a_role_that_lacks_the_right()
    {
        Evaluate("Member", planEntitled: true).Kind.Should().Be(AccessDecisionKind.Forbidden);
    }

    [Fact]
    public void A_right_without_entitlement_names_the_plan_not_the_role()
    {
        Evaluate("Owner", planEntitled: false).Message.Should().Contain("subscription");
    }

    private static AccessDecision Evaluate(string role, bool planEntitled)
    {
        var workspaceId = Guid.NewGuid();
        var request = new GatedProbe(
            workspaceId,
            PermissionAction.ManageWorkspaceSettings,
            ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), workspaceId, workspaceId));
        var descriptor = RequestDescriptorValidator.Create(typeof(GatedProbe));
        var snapshot = new ExecutionContextSnapshot(
            Guid.NewGuid(), Guid.NewGuid(), workspaceId, null,
            ApplicationPrincipalKind.Authenticated, descriptor.Scope, Guid.NewGuid().ToString("D"));
        var facts = new AccessFacts(
            UserExists: true, EmailVerified: true, AccountExists: true, AccountMemberRole: "Owner",
            WorkspaceExists: true, WorkspaceMemberRole: role, ResourceExists: true, ResourceAudience: null,
            ResourceMemberRole: null, HasExplicitResourcePermission: false, PermissionRules: [],
            SubscriptionRequirementSatisfied: planEntitled, FeatureEnabled: false,
            ActiveResourcePermissionRank: null, TargetPermissionRank: null);

        return new AccessPolicyEngine().Evaluate(descriptor, snapshot, facts, request);
    }

    public sealed record GatedProbe(Guid WorkspaceId, PermissionAction Action, ResourceRef Resource)
        : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IRequireSubscription
    {
        public string? MinimumTier => null;
    }
}
