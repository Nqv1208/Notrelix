using Notrelix.Application.Common.Requests.Execution;

namespace Notrelix.Application.Features.Automation.Rules.Services;

/// <summary>
/// AUT-020 fire-time check: whether a rule's runner holds a workspace permission now. It runs the same facts read and the
/// same permission engine the request pipeline uses for a workspace-scoped action, for the runner rather than the caller,
/// so a custom role's grants count and its removals apply. Any failure to decide answers false (fail closed).
/// </summary>
public sealed class AutomationRunnerAccess
{
    private readonly IAccessFactsProvider _facts;
    private readonly IAccessPolicyEvaluator _policy;

    public AutomationRunnerAccess(IAccessFactsProvider facts, IAccessPolicyEvaluator policy)
    {
        _facts = facts;
        _policy = policy;
    }

    /// <summary>
    /// True only when the engine allows the runner the named action on the rule now. The action is asked on the
    /// rule's own resource, as the enable path asks it: ManageIntegrations applies to a rule resource (a Webhook rule
    /// reaches the n8n integration), so a workspace-wide check would not match what enabling needs.
    /// </summary>
    public async Task<bool> HoldsRuleActionAsync(
        Guid accountId, Guid workspaceId, Guid ruleId, Guid runnerUserId, string actionName, CancellationToken cancellationToken)
    {
        try
        {
            var action = Enum.Parse<PermissionAction>(actionName, ignoreCase: false);
            var resource = ResourceRef.Create(ResourceKind.Create("automation.rule"), ruleId);
            var request = new WorkspaceActionRequest { Action = action, Resource = resource };
            var descriptor = new RequestDescriptor(
                typeof(WorkspaceActionRequest),
                ApplicationRequestKind.Query,
                ApplicationPrincipalKind.Authenticated,
                ApplicationScopeKind.Resource,
                ApplicationDataAccessKind.Read,
                new AccessRequirements(RequiresPermission: true, RequiresVerifiedEmail: false, RequiresSubscription: false, RequiresFeature: false),
                IsIdempotent: true,
                RequiresExpectedVersion: false);
            var context = new ExecutionContextSnapshot(
                runnerUserId, accountId, workspaceId, resource,
                ApplicationPrincipalKind.Authenticated, ApplicationScopeKind.Resource,
                CorrelationId: Guid.NewGuid().ToString("N"));

            var facts = await _facts.ResolveAsync(descriptor, context, request, cancellationToken);
            return _policy.Evaluate(descriptor, context, facts, request).Kind == AccessDecisionKind.Allowed;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // Fail closed: a permission that cannot be read is not held.
            return false;
        }
    }

    /// <summary>The action being asked of the runner, on the rule's resource.</summary>
    private sealed class WorkspaceActionRequest : IRequirePermission
    {
        public PermissionAction Action { get; init; }

        public ResourceRef? Resource { get; init; }
    }
}
