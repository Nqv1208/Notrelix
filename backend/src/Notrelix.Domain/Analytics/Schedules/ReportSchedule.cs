using static Notrelix.Domain.Analytics.AnalyticsRuleCodes;

namespace Notrelix.Domain.Analytics.Schedules;

/// <summary>
/// A recurring delivery of one dashboard: at every slot of its cadence a file of the dashboard is cut for each recipient, as that
/// recipient may read it at that moment, and an Inbox notice says it is ready. The dashboard owner creates and deletes it. The
/// schedule stores who and when, never a figure.
/// </summary>
public sealed class ReportSchedule : AggregateRoot, IWorkspaceScoped
{
    public const int MaxRecipients = 20;

    public Guid AccountId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public Guid DashboardId { get; private set; }
    public Guid OwnerUserId { get; private set; }
    public ReportCadence Cadence { get; private set; }
    public Guid[] RecipientUserIds { get; private set; } = [];

    /// <summary>The next slot to cut; moves forward each time a slot is taken.</summary>
    public DateTimeOffset NextRunAt { get; private set; }
    public DateTimeOffset? LastRunAt { get; private set; }

    private ReportSchedule() : base() { }

    public static ReportSchedule Create(
        Guid accountId, Guid workspaceId, Guid dashboardId, Guid ownerUserId, ReportCadence cadence,
        IEnumerable<Guid> recipients, DateTimeOffset at)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(workspaceId);
        Guard.NotEmpty(dashboardId);
        Guard.NotEmpty(ownerUserId);
        if (!Enum.IsDefined(cadence))
            throw new BusinessRuleException(Analytics_Schedule_CadenceInvalid, "The cadence must be daily, weekly or monthly.");

        var distinct = recipients.Where(r => r != Guid.Empty).Distinct().ToList();
        if (distinct.Count is 0 or > MaxRecipients)
            throw new BusinessRuleException(Analytics_Schedule_RecipientCount, $"A schedule has 1 to {MaxRecipients} recipients.");

        var schedule = new ReportSchedule
        {
            AccountId = accountId,
            WorkspaceId = workspaceId,
            DashboardId = dashboardId,
            OwnerUserId = ownerUserId,
            Cadence = cadence,
            RecipientUserIds = [.. distinct],
            NextRunAt = ReportCadences.NextAfter(cadence, at),
        };
        schedule.SetAuditOnCreate(ownerUserId, at);
        return schedule;
    }

    /// <summary>Takes the due slot: the next one is the first after <paramref name="now"/>, so a long stop never replays missed slots.</summary>
    public void TakeSlot(DateTimeOffset now)
    {
        LastRunAt = now;
        NextRunAt = ReportCadences.NextAfter(Cadence, now);
    }
}
