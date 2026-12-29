using System.Globalization;
using Notrelix.Application.Features.WorkManagement.Abstractions;
using Notrelix.Application.Features.WorkManagement.Common;
using Notrelix.Application.Features.Workspaces.Public.Settings;

namespace Notrelix.Application.Features.WorkManagement.BoardItems.Services;

public enum CalendarChangeOutcome
{
    /// <summary>The item took the provider's title or date.</summary>
    Applied,

    /// <summary>The item already held what the fact says.</summary>
    Unchanged,

    /// <summary>The item is gone, archived or in another workspace, or nothing in the fact could be applied.</summary>
    Skipped,
}

/// <summary>
/// Work Management's effect of a calendar change: a provider event that is linked to one of this workspace's items changed its title
/// or date, and the binding takes the provider copy (a Pull binding; on any other binding Integrations never publishes the fact and
/// the Notrelix value stays). The change goes through the item's own rename and timeline methods, so it raises the same item events,
/// bumps the version and is attributed to a person like any other edit. A provider removal never reaches here: the item stays.
/// A value the item cannot hold (an over-long title, a due date before the start) is left out and the rest is applied.
/// </summary>
public sealed class ApplyCalendarChangeUseCase(
    IWorkManagementDbContext context, IDateTimeProvider clock, IWorkspaceTimeZoneFacts? timeZones = null)
{
    public async Task<CalendarChangeOutcome> ApplyAsync(
        Guid workspaceId, Guid itemId, string? title, DateTime? dueDate, Guid actorUserId, CancellationToken cancellationToken)
    {
        var item = await context.BoardItems
            .FirstOrDefaultAsync(i => i.Id == itemId && i.WorkspaceId == workspaceId && i.DeletedAt == null, cancellationToken);
        if (item is null || item.IsArchived || actorUserId == Guid.Empty) return CalendarChangeOutcome.Skipped;

        var now = clock.UtcNow;
        var before = item.Version;
        var applicable = false;

        var name = title?.Trim();
        if (!string.IsNullOrEmpty(name) && name.Length <= BoardItem.NameMaxLength)
        {
            applicable = true;
            item.Rename(name, actorUserId, now);
        }

        if (dueDate is { } due)
        {
            applicable = true;
            // An all-day event names a day (midnight UTC here); a timed one is an instant, whose day is the Workspace's.
            // shortcut: a timed event starting exactly at 00:00 UTC reads as all-day, which only differs west of Greenwich;
            // carry an all-day flag on the fact once a Workspace can take such a zone.
            var workspaceClock = await WorkspaceClock.ReadAsync(timeZones, workspaceId, cancellationToken);
            var provided = DateTime.SpecifyKind(due, DateTimeKind.Utc);
            var day = DateOnly.FromDateTime(
                provided.TimeOfDay == TimeSpan.Zero ? provided : workspaceClock.Show(new DateTimeOffset(provided)).DateTime);
            // An item already due that day keeps its time; otherwise the day ends where a date picker ends it.
            var onDay = item.DueAt is { } held && DateOnly.FromDateTime(workspaceClock.Show(held).DateTime) == day;
            if (!onDay && workspaceClock.TryReadDue(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), DateForms.Iso, out var at))
            {
                try
                {
                    item.SetTimeline(item.StartedAt, at, actorUserId, now);
                }
                catch (Notrelix.Domain.Common.Exceptions.BusinessRuleException)
                {
                    // A due date before the start date stays as it was; the title above is kept.
                }
            }
        }

        if (!applicable) return CalendarChangeOutcome.Skipped;
        return item.Version == before ? CalendarChangeOutcome.Unchanged : CalendarChangeOutcome.Applied;
    }
}
