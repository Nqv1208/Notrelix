using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Calendar.DTOs;

namespace Notrelix.Application.Features.Integrations.Calendar.Queries.ListItemCalendarLinks;

/// <summary>
/// How the calendar bindings of the workspace stand to one item: those that hold it, and those that could take it (Push or Both). A conflict is shown to those who manage
/// integrations (Owner and Admin in the baseline), so the read asks the same permission as the Calendar page.
/// </summary>
public sealed record ListItemCalendarLinksQuery(Guid WorkspaceId, Guid ItemId)
    : IQuery<Result<IReadOnlyList<CalendarItemLinkDto>>>, IReadRequest, IWorkspaceRequest, IAuthenticatedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public sealed class ListItemCalendarLinksQueryHandler(IIntegrationDbContext context)
    : IRequestHandler<ListItemCalendarLinksQuery, Result<IReadOnlyList<CalendarItemLinkDto>>>
{
    public async Task<Result<IReadOnlyList<CalendarItemLinkDto>>> Handle(
        ListItemCalendarLinksQuery request, CancellationToken cancellationToken)
    {
        var bindings = await context.CalendarIntegrations
            .AsNoTracking()
            .Include(ci => ci.EventLinks)
            .Where(ci => ci.WorkspaceId == request.WorkspaceId && ci.DeletedAt == null && ci.IsActive
                && (ci.SyncDirection != CalendarSyncDirection.Pull || ci.EventLinks.Any(l => l.InternalEventId == request.ItemId)))
            .OrderBy(ci => ci.CreatedAt)
            .ToListAsync(cancellationToken);

        var links = bindings.Select(b =>
        {
            var link = b.EventLinks.SingleOrDefault(l => l.InternalEventId == request.ItemId);
            return new CalendarItemLinkDto(
                b.Id,
                b.Provider.ToString(),
                b.ExternalCalendarId,
                b.SyncDirection.ToString(),
                link is not null,
                link?.ProviderDeletedAt is not null,
                link?.ConflictDetectedAt is null ? null : CalendarIntegrationMapper.ConflictOf(link));
        }).ToList();
        return Result<IReadOnlyList<CalendarItemLinkDto>>.Success(links);
    }
}
