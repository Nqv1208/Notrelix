using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Placements.Services;

namespace Notrelix.Application.Features.Analytics.Placements.Commands.RebuildWorkspacePlacements;

/// <summary>Audit action names of the Analytics operator actions.</summary>
public static class AnalyticsAuditActions
{
    public const string PlacementsRebuilt = "analytics.placements.rebuilt";
}

/// <summary>
/// Analytics-owned rebuild use case: fetches the producer-owned placement
/// snapshot through the Analytics source/rebuild Port (delegated by
/// Infrastructure to the WorkManagement Public projection-source contract)
/// and reconciles the local projection for one Workspace. Not an outbox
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
    private readonly IWorkItemProjectionSourceAdapter _projectionSource;
    private readonly WorkspaceWorkItemPlacementService _service;
    private readonly IAuditService? _audit;
    private readonly ICurrentRequestContext? _requestContext;

    // The audit pair is optional so a test can build the handler over the projection alone; the host always supplies it.
    public RebuildWorkspacePlacementsCommandHandler(
        IWorkItemProjectionSourceAdapter projectionSource,
        WorkspaceWorkItemPlacementService service,
        IAuditService? audit = null,
        ICurrentRequestContext? requestContext = null)
    {
        _projectionSource = projectionSource;
        _service = service;
        _audit = audit;
        _requestContext = requestContext;
    }

    public async Task<Result<int>> Handle(
        RebuildWorkspacePlacementsCommand request,
        CancellationToken cancellationToken)
    {
        var snapshot = await _projectionSource.GetWorkspacePlacementsAsync(
            request.WorkspaceId, cancellationToken);

        await _service.RebuildWorkspaceAsync(request.WorkspaceId, snapshot, cancellationToken);

        // The rebuild changes derived rows for a whole workspace, so who ran it and how many rows it covered is recorded.
        if (_audit is not null && _requestContext is not null)
            await _audit.RecordAsync(
                request.WorkspaceId, _requestContext.UserId, AnalyticsAuditActions.PlacementsRebuilt,
                request.Resource, AuditMetadata.Create(), AuditSeverity.Info,
                cancellationToken: cancellationToken,
                change: new AuditChange(null, null, null, new { rows = snapshot.Count }));

        return Result<int>.Success(snapshot.Count);
    }
}
