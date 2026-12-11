using Notrelix.API.Extensions;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Governance.Abstractions;
using Notrelix.Application.Features.Governance.AuditLog.Queries.ListAuditLog;

namespace Notrelix.API.Endpoints.Governance.AuditLog;

public static class MapAuditLogEndpoints
{
    public static IEndpointRouteBuilder MapAuditLogEndpoints_(this IEndpointRouteBuilder app)
    {
        var workspace = app.MapGroup("/api/v1/workspaces/{workspaceId:guid}").WithTags("Governance.AuditLog").WithOpenApi();

        workspace.MapWorkspaceGet("/audit-logs", async (
                Guid workspaceId,
                string? resourceType,
                Guid? resourceId,
                Guid? actorUserId,
                string? action,
                string? outcome,
                string? severity,
                DateTimeOffset? occurredFrom,
                DateTimeOffset? occurredTo,
                string? cursor,
                int? limit,
                ISender sender,
                CancellationToken ct) =>
            (await sender.Send(new ListAuditLogQuery(
                workspaceId, resourceType, resourceId, actorUserId, action, outcome, severity,
                occurredFrom, occurredTo, cursor, limit), ct)).ToApiResult())
            .WithName("Governance.AuditLog.List")
            .WithSummary("The workspace audit log, newest first (Owner and Admin)")
            .WithDescription("Audit rows of the workspace as a cursor page: default 50, max 200 (limit). Pass nextCursor back as cursor for the next page. Filters are optional and combine: resourceType, resourceId, actorUserId, action, outcome, severity, occurredFrom (inclusive) and occurredTo (exclusive). A Member is refused (403) and the refusal is audited.")
            .Produces<CursorPage<AuditLogEntryDto>>(StatusCodes.Status200OK, "application/json")
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);

        return app;
    }
}
