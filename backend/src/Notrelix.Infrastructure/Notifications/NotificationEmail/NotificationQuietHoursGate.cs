using Notrelix.Application.Features.Identity.Public.Queries;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Notifications.NotificationEmail;

/// <summary>
/// Who is inside their daily quiet hours or a pause right now. The notification email and the daily digest hold their mail for
/// these people: the email is not settled, so the first pass after the window sends it. The window is read in the person's profile time zone
/// (UTC when it is unset or unknown); a pause ends at its instant. In-app notifications are not affected.
/// </summary>
public sealed class NotificationQuietHoursGate(ApplicationDbContext context, IIdentityUserFacts identity)
{
    public async Task<IReadOnlySet<Guid>> QuietNowAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var sets = await context.NotificationPreferenceSets.AsNoTracking()
            .Where(s => s.QuietHours.Enabled || s.PausedUntil > now)
            .Select(s => new { s.UserId, s.QuietHours, s.PausedUntil })
            .ToListAsync(cancellationToken);
        if (sets.Count == 0)
            return new HashSet<Guid>();

        var zones = await identity.FindTimezonesAsync(sets.Select(s => s.UserId).ToList(), cancellationToken);
        return sets
            .Where(s => s.PausedUntil > now || s.QuietHours.IsQuietAt(now, Zone(zones.GetValueOrDefault(s.UserId))))
            .Select(s => s.UserId)
            .ToHashSet();
    }

    public static TimeZoneInfo Zone(string? id) =>
        !string.IsNullOrWhiteSpace(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : TimeZoneInfo.Utc;
}
