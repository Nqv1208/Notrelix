using Notrelix.Application.Features.WorkManagement.Abstractions;
using Notrelix.Application.Features.WorkManagement.Common;
using Notrelix.Application.Features.WorkManagement.Public.CalendarSource;
using Notrelix.Application.Features.Workspaces.Public.Settings;

namespace Notrelix.Infrastructure.CrossContext.Integrations.WorkManagement;

/// <summary>Work Management-owned implementation of the Item facts consumed by Integrations' calendar push.</summary>
public sealed class WorkItemCalendarFactsAdapter(IWorkManagementDbContext context, IWorkspaceTimeZoneFacts timeZones) : IWorkItemCalendarFacts
{
    public async Task<WorkItemCalendarFacts?> FindAsync(Guid workspaceId, Guid itemId, CancellationToken cancellationToken)
    {
        var item = await context.BoardItems
            .AsNoTracking()
            .Where(i => i.Id == itemId && i.WorkspaceId == workspaceId && i.DeletedAt == null)
            .Select(i => new { i.BoardId, i.Name, i.DueAt, i.IsArchived })
            .FirstOrDefaultAsync(cancellationToken);
        if (item is null) return null;

        // A due is a moment; the day it falls on is the Workspace's, not UTC's.
        DateOnly? day = null;
        if (item.DueAt is { } due)
        {
            var clock = await WorkspaceClock.ReadAsync(timeZones, workspaceId, cancellationToken);
            day = DateOnly.FromDateTime(clock.Show(due).DateTime);
        }

        return new WorkItemCalendarFacts(item.BoardId, item.Name, day, item.IsArchived);
    }
}
