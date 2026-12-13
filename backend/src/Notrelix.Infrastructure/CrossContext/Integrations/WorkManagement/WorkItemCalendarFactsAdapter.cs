using Notrelix.Application.Features.WorkManagement.Abstractions;
using Notrelix.Application.Features.WorkManagement.Public.CalendarSource;

namespace Notrelix.Infrastructure.CrossContext.Integrations.WorkManagement;

/// <summary>Work Management-owned implementation of the Item facts consumed by Integrations' calendar push.</summary>
public sealed class WorkItemCalendarFactsAdapter(IWorkManagementDbContext context) : IWorkItemCalendarFacts
{
    public async Task<WorkItemCalendarFacts?> FindAsync(Guid workspaceId, Guid itemId, CancellationToken cancellationToken)
        => await context.BoardItems
            .AsNoTracking()
            .Where(i => i.Id == itemId && i.WorkspaceId == workspaceId && i.DeletedAt == null)
            .Select(i => new WorkItemCalendarFacts(i.BoardId, i.Name, i.DueAt, i.IsArchived))
            .FirstOrDefaultAsync(cancellationToken);
}
