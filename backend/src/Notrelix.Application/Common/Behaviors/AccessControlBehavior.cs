using Notrelix.Application.Common.Diagnostics;
using Notrelix.Application.Common.Requests.Execution;

namespace Notrelix.Application.Common.Behaviors;

public sealed class AccessControlBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private static readonly AccessFacts NoFacts = new(
        false, false, false, null, false, null, false, null, null, false, [], false, false, null, null);

    private readonly IRequestDescriptorRegistry _descriptors;
    private readonly IExecutionContextReader _executionContext;
    private readonly IAccessFactsProvider _factsProvider;
    private readonly IAccessPolicyEvaluator _policy;
    private readonly PipelineMetrics _metrics;
    private readonly IDeniedAttemptRecorder _deniedAttempts;
    private readonly ILogger<AccessControlBehavior<TRequest, TResponse>> _logger;

    public AccessControlBehavior(
        IRequestDescriptorRegistry descriptors,
        IExecutionContextReader executionContext,
        IAccessFactsProvider factsProvider,
        IAccessPolicyEvaluator policy,
        PipelineMetrics metrics,
        IDeniedAttemptRecorder deniedAttempts,
        ILogger<AccessControlBehavior<TRequest, TResponse>> logger)
    {
        _descriptors = descriptors;
        _executionContext = executionContext;
        _factsProvider = factsProvider;
        _policy = policy;
        _metrics = metrics;
        _deniedAttempts = deniedAttempts;
        _logger = logger;
    }

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var descriptor = _descriptors.GetRequired(typeof(TRequest));
        var context = _executionContext.Snapshot
            ?? throw new SecurityMisconfigurationException(
                $"Execution context is not resolved for {descriptor.RequestType.Name}.");
        var facts = descriptor.Access.RequiresDatastoreFacts
            ? await ResolveFactsAsync(descriptor, context, request, cancellationToken)
            : NoFacts;
        AccessDecision decision;
        PermissionAction? deniedAction = null;
        using (PipelineActivitySource.Instance.StartActivity("policy.evaluate"))
        {
            decision = _policy.Evaluate(descriptor, context, facts, request);
        }

        RecordDecision(descriptor, decision, request);

        // A use case needing several permission actions (IRequireAdditionalPermission)
        // is allowed only when every action is allowed over its own facts and rules.
        if (decision.Kind == AccessDecisionKind.Allowed && request is IRequireAdditionalPermission additional)
        {
            var permissionOnly = descriptor with { Access = new AccessRequirements(true, false, false, false) };
            foreach (var actionName in additional.AdditionalActionNames)
            {
                if (!Enum.TryParse<PermissionAction>(actionName, ignoreCase: false, out var action) || !Enum.IsDefined(action))
                {
                    throw new SecurityMisconfigurationException(
                        $"{descriptor.RequestType.Name} names an unknown additional action '{actionName}'.");
                }

                var probe = new ExtraActionProbe(action, additional.Resource);
                var probeFacts = await ResolveFactsAsync(permissionOnly, context, probe, cancellationToken);
                var probeDecision = _policy.Evaluate(permissionOnly, context, probeFacts, probe);
                RecordDecision(permissionOnly, probeDecision, probe);
                if (probeDecision.Kind != AccessDecisionKind.Allowed)
                {
                    decision = probeDecision;
                    deniedAction = action;
                    break;
                }
            }
        }

        switch (decision.Kind)
        {
            case AccessDecisionKind.Allowed:
                return await next();
            case AccessDecisionKind.Unauthorized:
                throw new UnauthorizedException(decision.Message ?? "Authentication required.");
            case AccessDecisionKind.NotFound:
                if (request is IRequirePermission permission && permission.Resource is not null)
                {
                    throw new NotFoundException(permission.Resource.Kind.ToString(), permission.Resource.ResourceId);
                }

                throw new NotFoundException(descriptor.RequestType.Name, Guid.Empty);
            case AccessDecisionKind.SecurityMisconfiguration:
                throw new SecurityMisconfigurationException(decision.Message ?? "Invalid access contract.");
            default:
                // The refusal is recorded before it is thrown: the audit write runs in its own transaction and never
                // changes the refusal the caller receives.
                if (deniedAction is null && request is IRequirePermission refused)
                {
                    deniedAction = refused.Action;
                }

                if (deniedAction is { } governed && DeniedAttemptPolicy.IsGoverned(governed))
                {
                    await RecordDeniedAttemptAsync(context, request, governed, decision, cancellationToken);
                }

                throw new ForbiddenException(
                    decision.Message ?? "You do not have permission to perform this action.",
                    decision.Code);
        }
    }

    private sealed record ExtraActionProbe(PermissionAction Action, ResourceRef? Resource) : IRequirePermission;

    private void RecordDecision(RequestDescriptor descriptor, AccessDecision decision, object request)
    {
        _metrics.AuthorizationDecisions.Add(
            1,
            new KeyValuePair<string, object?>("decision.kind", decision.Kind.ToString()));

        if (decision.Kind == AccessDecisionKind.Allowed)
        {
            return;
        }

        // Denials are recorded with code-bounded categories and structural
        // identifiers only. The decision message is deliberately excluded: it is
        // policy prose that may describe the rule or resource and must not
        // become a log payload.
        var permission = request as IRequirePermission;

        _logger.LogWarning(
            "Authorization denied {RequestName} {PrincipalKind} {ResourceKind} {PermissionAction} {DecisionKind}",
            descriptor.RequestType.Name,
            descriptor.Principal.ToString(),
            permission?.Resource?.Kind.ToString() ?? "-",
            permission?.Action.ToString() ?? "-",
            decision.Kind.ToString());
    }

    private async Task RecordDeniedAttemptAsync(
        ExecutionContextSnapshot context,
        object request,
        PermissionAction action,
        AccessDecision decision,
        CancellationToken cancellationToken)
    {
        // Only a person who is an active member of the workspace is recorded: a request that carries no workspace or
        // no user has no row to attribute it to. The pipeline never reaches here for a non-member (NotFound first).
        if (context.AccountId is not { } accountId || context.WorkspaceId is not { } workspaceId
            || context.UserId is not { } userId || userId == Guid.Empty)
        {
            return;
        }

        var resource = request is IRequirePermission permission ? permission.Resource : null;
        try
        {
            await _deniedAttempts.RecordAsync(
                new DeniedAttempt(accountId, workspaceId, userId, action.ToString(), resource, decision.Code),
                cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The refusal the caller receives never depends on the audit write.
            _logger.LogError(exception, "Denied attempt audit failed for {PermissionAction}", action);
        }
    }

    private async Task<AccessFacts> ResolveFactsAsync(
            RequestDescriptor descriptor,
            ExecutionContextSnapshot context,
            object request,
            CancellationToken cancellationToken)
    {
        using var stage = PipelineActivitySource.Instance.StartActivity("access_facts.query");
        return await _factsProvider.ResolveAsync(descriptor, context, request, cancellationToken);
    }
}
