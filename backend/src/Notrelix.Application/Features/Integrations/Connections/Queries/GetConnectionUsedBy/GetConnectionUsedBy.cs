using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Automation.Public.ConnectionUsage;
using Notrelix.Application.Features.Integrations.Abstractions;

namespace Notrelix.Application.Features.Integrations.Connections.Queries.GetConnectionUsedBy;

/// <summary>
/// One Automation rule that uses a connection, as the connection's "Used by" and "runs as" read it: its name, whether it
/// is on a board or the workspace, whether it is enabled, the person it runs as and how many of its runs are queued.
/// </summary>
public sealed record ConnectionRuleUsageDto(
    Guid RuleId,
    string Name,
    string Scope,
    Guid? BoardId,
    string Status,
    Guid? RunnerUserId,
    int QueuedRuns)
{
    public static ConnectionRuleUsageDto From(AutomationRuleUsingConnection rule) => new(
        rule.RuleId,
        rule.Name,
        rule.BoardId is null ? "workspace" : "board",
        rule.BoardId,
        rule.IsEnabled ? "enabled" : "disabled",
        rule.RunnerUserId,
        rule.QueuedRuns);
}

public sealed record IntegrationConnectionUsedByDto(IReadOnlyList<ConnectionRuleUsageDto> Rules);

/// <summary>
/// The Automation rules that reference one connection. Read by the members who manage integrations. A connection of
/// another workspace, a disconnected one and an id that does not exist are all NotFound.
/// </summary>
public sealed record GetConnectionUsedByQuery(Guid WorkspaceId, Guid ConnectionId)
    : IQuery<Result<IntegrationConnectionUsedByDto>>, IReadRequest, IWorkspaceRequest, IAuthenticatedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public sealed class GetConnectionUsedByQueryHandler
    : IRequestHandler<GetConnectionUsedByQuery, Result<IntegrationConnectionUsedByDto>>
{
    private readonly IIntegrationDbContext _context;
    private readonly IAutomationConnectionUsage _usage;

    public GetConnectionUsedByQueryHandler(IIntegrationDbContext context, IAutomationConnectionUsage usage)
    {
        _context = context;
        _usage = usage;
    }

    public async Task<Result<IntegrationConnectionUsedByDto>> Handle(GetConnectionUsedByQuery request, CancellationToken ct)
    {
        await IntegrationConnectionLookup.RequireAsync(_context, request.WorkspaceId, request.ConnectionId, ct);

        var rules = await _usage.ListRulesUsingAsync(request.WorkspaceId, request.ConnectionId, ct);
        return Result<IntegrationConnectionUsedByDto>.Success(new IntegrationConnectionUsedByDto(
            rules.Select(ConnectionRuleUsageDto.From).ToList()));
    }
}
