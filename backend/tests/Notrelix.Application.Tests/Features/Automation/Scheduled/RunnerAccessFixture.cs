using Notrelix.Application.Features.Automation.Rules.Services;

namespace Notrelix.Application.Tests.Features.Automation.Scheduled;

/// <summary>
/// The runner's effective workspace access for a fire-time check: the real permission engine over a facts read that
/// reports the runner's built-in role and, when given, its custom role.
/// </summary>
internal static class RunnerAccessFixture
{
    public static AutomationRunnerAccess For(string role, AccessCustomRole? customRole = null)
    {
        var facts = new Mock<IAccessFactsProvider>();
        facts.Setup(f => f.ResolveAsync(
                It.IsAny<RequestDescriptor>(), It.IsAny<ExecutionContextSnapshot>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AccessFacts(
                UserExists: true,
                EmailVerified: true,
                AccountExists: true,
                AccountMemberRole: null,
                WorkspaceExists: true,
                WorkspaceMemberRole: role,
                ResourceExists: true,
                ResourceAudience: null,
                ResourceMemberRole: null,
                HasExplicitResourcePermission: false,
                PermissionRules: Array.Empty<AccessPermissionRule>(),
                SubscriptionRequirementSatisfied: true,
                FeatureEnabled: true,
                ActiveResourcePermissionRank: null,
                TargetPermissionRank: null)
            {
                CustomRole = customRole,
            });
        return new AutomationRunnerAccess(facts.Object, new AccessPolicyEngine());
    }
}
