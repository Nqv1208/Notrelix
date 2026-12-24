using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Placements.Services;

namespace Notrelix.Application.Features.Analytics.Placements.Commands.RebuildWorkspacePlacements;

/// <summary>Audit action names of the Analytics operator actions.</summary>
public static class AnalyticsAuditActions
{
    public const string PlacementsRebuilt = "analytics.placements.rebuilt";
}

/// <summary>
/// Analytics-owned rebuild use case: makes the placement projection of one
/// Workspace equal to the producer's current placements. Not an outbox
/// replay; no Work DbContext access.
/// </summary>
public record RebuildWorkspacePlacementsCommand(Guid WorkspaceId)
    : ICommand<Result<int>>, IAuthenticatedRequest, IWorkspaceRequest, IWriteRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageWorkspaceSettings;
    public ResourceRef Resource =>
        ResourceRef.Create(ResourceKind.Create("analytics.placement"), WorkspaceId, WorkspaceId);
}

public class RebuildWorkspacePlacementsCommandHandler
    : IRequestHandler<RebuildWorkspacePlacementsCommand, Result<int>>
{
    private readonly WorkspaceWorkItemPlacementService _service;
    private readonly IAuditService _audit;
    private readonly ICurrentRequestContext _requestContext;

    public RebuildWorkspacePlacementsCommandHandler(
        WorkspaceWorkItemPlacementService service,
        IAuditService audit,
        ICurrentRequestContext requestContext)
    {
        _service = service;
        _audit = audit;
        _requestContext = requestContext;
    }

    public async Task<Result<int>> Handle(
        RebuildWorkspacePlacementsCommand request,
        CancellationToken cancellationToken)
    {
        var rows = await _service.RebuildWorkspaceAsync(request.WorkspaceId, cancellationToken);

        // The rebuild changes derived rows for a whole workspace, so who ran it and how many rows it covered is recorded.
        await _audit.RecordAsync(
            request.WorkspaceId, _requestContext.UserId, AnalyticsAuditActions.PlacementsRebuilt,
            request.Resource, AuditMetadata.Create(), AuditSeverity.Info,
            cancellationToken: cancellationToken,
            change: new AuditChange(null, null, null, new { rows }));

        return Result<int>.Success(rows);
    }
}
