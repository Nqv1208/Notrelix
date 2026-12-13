using global::Notrelix.Application.Common.Models;
using Notrelix.Domain.Integrations;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Calendar.DTOs;

namespace Notrelix.Application.Features.Integrations.Calendar.Queries.ListCalendarIntegrations;

/// <summary>The active calendar bindings of the workspace with their sync health and conflicts. Read by those who manage integrations.</summary>
public sealed record ListCalendarIntegrationsQuery(Guid WorkspaceId)
    : IQuery<Result<IReadOnlyList<CalendarIntegrationDto>>>, IReadRequest, IWorkspaceRequest, IAuthenticatedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public sealed class ListCalendarIntegrationsQueryHandler(IIntegrationDbContext context, IDateTimeProvider clock)
    : IRequestHandler<ListCalendarIntegrationsQuery, Result<IReadOnlyList<CalendarIntegrationDto>>>
{
    public async Task<Result<IReadOnlyList<CalendarIntegrationDto>>> Handle(
        ListCalendarIntegrationsQuery request, CancellationToken cancellationToken)
    {
        var bindings = await context.CalendarIntegrations
            .AsNoTracking()
            .Include(ci => ci.EventLinks)
            .Where(ci => ci.WorkspaceId == request.WorkspaceId && ci.DeletedAt == null && ci.IsActive)
            .OrderBy(ci => ci.CreatedAt)
            .ToListAsync(cancellationToken);

        var now = clock.UtcNow;
        return Result<IReadOnlyList<CalendarIntegrationDto>>.Success(
            bindings.Select(b => CalendarIntegrationMapper.ToDto(b, now)).ToList());
    }
}
