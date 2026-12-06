using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Execution;
using Notrelix.Application.Features.Integrations.Abstractions;

namespace Notrelix.Application.Features.Integrations.Execution;

/// <summary>Who an integration runs as for one run: the person who connected it.</summary>
public sealed record IntegrationPrincipal(Guid AccountId, Guid WorkspaceId, Guid ConnectionId, Guid ConnectorUserId);

/// <summary>
/// The execution principal of an integration (UC-INT-H07, lead decision 2026-12-06). An integration runs as the person
/// who connected it, limited to that person's own permissions at the moment of the run. If the connection is no longer
/// usable, the person has left the workspace, or they no longer hold the permission, the run is refused with a stable
/// reason code the caller records. The person who triggered the run (or an admin who could do more) never widens it.
/// Any code that makes an integration write into another context must ask here first.
/// </summary>
public interface IIntegrationExecutionPrincipal
{
    /// <summary>The connector may still run: the connection is usable and they are an active member of the workspace.</summary>
    Task<Result<IntegrationPrincipal>> ResolveAsync(Guid workspaceId, Guid connectionId, CancellationToken cancellationToken);

    /// <summary>
    /// As <see cref="ResolveAsync"/>, and the connector holds the canonical decision of <paramref name="request"/> (the command of
    /// the context that owns the change, never dispatched here) on its resource.
    /// </summary>
    Task<Result<IntegrationPrincipal>> AuthorizeAsync<TRequest>(
        Guid workspaceId, Guid connectionId, TRequest request, CancellationToken cancellationToken)
        where TRequest : IRequirePermission;
}

public sealed class IntegrationExecutionPrincipal : IIntegrationExecutionPrincipal
{
    public const string ConnectionNotUsable = "integrations.principal.connection-not-usable";
    public const string ConnectorRemoved = "integrations.principal.connector-removed";
    public const string ConnectorForbidden = "integrations.principal.connector-forbidden";

    private readonly IIntegrationDbContext _context;
    private readonly IWorkspaceAccessResolver _membership;
    private readonly IRequestDescriptorRegistry _descriptors;
    private readonly IAccessFactsProvider _factsProvider;
    private readonly IAccessPolicyEvaluator _policy;

    public IntegrationExecutionPrincipal(
        IIntegrationDbContext context,
        IWorkspaceAccessResolver membership,
        IRequestDescriptorRegistry descriptors,
        IAccessFactsProvider factsProvider,
        IAccessPolicyEvaluator policy)
    {
        _context = context;
        _membership = membership;
        _descriptors = descriptors;
        _factsProvider = factsProvider;
        _policy = policy;
    }

    public async Task<Result<IntegrationPrincipal>> ResolveAsync(
        Guid workspaceId, Guid connectionId, CancellationToken cancellationToken)
    {
        var connection = await _context.IntegrationConnections.AsNoTracking().FirstOrDefaultAsync(c =>
            c.Id == connectionId && c.WorkspaceId == workspaceId && c.DeletedAt == null, cancellationToken);
        if (connection is null
            || connection.Status is not (IntegrationConnectionStatus.Active or IntegrationConnectionStatus.Error)
            || connection.CreatedBy is not { } connector
            || connector == Guid.Empty)
        {
            return Refuse(ConnectionNotUsable, "The connection is not active, so it does not run.");
        }

        var access = await _membership.ResolveAsync(workspaceId, connector, cancellationToken);
        if (!access.CanAccess || !access.IsWorkspaceActive)
        {
            return Refuse(
                ConnectorRemoved,
                "The person who connected this integration is no longer a member of the workspace, so it does not run. Reconnect it as a current member.");
        }

        return Result<IntegrationPrincipal>.Success(new IntegrationPrincipal(access.AccountId, workspaceId, connection.Id, connector));
    }

    public async Task<Result<IntegrationPrincipal>> AuthorizeAsync<TRequest>(
        Guid workspaceId, Guid connectionId, TRequest request, CancellationToken cancellationToken)
        where TRequest : IRequirePermission
    {
        var resolved = await ResolveAsync(workspaceId, connectionId, cancellationToken);
        if (!resolved.Succeeded) return resolved;
        var principal = resolved.Data!;

        // The exact decision the HTTP pipeline takes for this request, asked for the connector instead of a caller.
        var descriptor = _descriptors.GetRequired(typeof(TRequest));
        var snapshot = new ExecutionContextSnapshot(
            principal.ConnectorUserId, principal.AccountId, workspaceId, request.Resource,
            ApplicationPrincipalKind.Authenticated, ApplicationScopeKind.Resource, connectionId.ToString("D"));
        var facts = await _factsProvider.ResolveAsync(descriptor, snapshot, request, cancellationToken);
        if (_policy.Evaluate(descriptor, snapshot, facts, request).Kind != AccessDecisionKind.Allowed)
        {
            return Refuse(
                ConnectorForbidden,
                "The person who connected this integration no longer has permission to do this, so it does not run.");
        }

        return resolved;
    }

    private static Result<IntegrationPrincipal> Refuse(string code, string message)
        => Result<IntegrationPrincipal>.Failure(new ApplicationError(code, message, ApplicationErrorType.Forbidden));

}
