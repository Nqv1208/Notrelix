using Notrelix.Domain.Integrations.Calendar.Events;
using Notrelix.Domain.Integrations.Sync;
using static Notrelix.Domain.Integrations.IntegrationRuleCodes;

namespace Notrelix.Domain.Integrations.Calendar;

public class CalendarEventLink : Entity
{
    public Guid IntegrationId { get; private set; }
    public Guid InternalEventId { get; private set; }
    public string ExternalEventId { get; private set; } = null!;
    public string? ETag { get; private set; }

    /// <summary>The provider removed the event. The item is untouched; the link stays as history (INT-018).</summary>
    public DateTimeOffset? ProviderDeletedAt { get; private set; }

    /// <summary>The provider copy differs from the value Notrelix holds. Notrelix keeps its value; the difference is recorded for display.</summary>
    public DateTimeOffset? ConflictDetectedAt { get; private set; }
    public string? ConflictProviderTitle { get; private set; }
    public DateTime? ConflictProviderDueDate { get; private set; }

    private CalendarEventLink() : base() { }

    public static CalendarEventLink Create(Guid integrationId, Guid internalEventId, string externalEventId, string? eTag = null)
    {
        Guard.NotEmpty(integrationId);
        Guard.NotEmpty(internalEventId);
        Guard.NotNullOrWhiteSpace(externalEventId);

        return new CalendarEventLink
        {
            IntegrationId = integrationId,
            InternalEventId = internalEventId,
            ExternalEventId = externalEventId,
            ETag = eTag
        };
    }

    public void UpdateETag(string? eTag)
    {
        ETag = eTag;
    }

    public void MarkProviderDeleted(DateTimeOffset at) => ProviderDeletedAt ??= at;

    public void ClearProviderDeleted() => ProviderDeletedAt = null;

    /// <summary>Records what the provider holds without changing the Notrelix value. Returns true when this is a new or different conflict.</summary>
    public bool RecordConflict(string? providerTitle, DateTime? providerDueDate, DateTimeOffset at)
    {
        var same = ConflictDetectedAt is not null
            && ConflictProviderTitle == providerTitle
            && ConflictProviderDueDate == providerDueDate;
        if (same) return false;
        ConflictDetectedAt = at;
        ConflictProviderTitle = providerTitle;
        ConflictProviderDueDate = providerDueDate;
        return true;
    }

    /// <summary>The Notrelix value was written to the provider: the link points at the event written, takes its revision, and any removal mark or difference is settled.</summary>
    public void Replace(string externalEventId, string? eTag)
    {
        Guard.NotNullOrWhiteSpace(externalEventId);
        ExternalEventId = externalEventId;
        ETag = eTag;
        ProviderDeletedAt = null;
        ClearConflict();
    }

    public void ClearConflict()
    {
        ConflictDetectedAt = null;
        ConflictProviderTitle = null;
        ConflictProviderDueDate = null;
    }
}

public class CalendarIntegration : SoftDeletableAggregateRoot, IWorkspaceScoped
{
    public Guid AccountId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public Guid ConnectionId { get; private set; }
    public string WebhookPath { get; private set; } = null!;
    public CalendarProvider Provider { get; private set; }
    public CalendarSyncDirection SyncDirection { get; private set; }
    public bool IsActive { get; private set; }

    /// <summary>The provider calendar the binding reads, as the provider names it. Null until one is chosen.</summary>
    public string? ExternalCalendarId { get; private set; }

    public SyncStatus SyncStatus { get; private set; }
    public Guid? SyncRunId { get; private set; }
    public DateTimeOffset? SyncStartedAt { get; private set; }
    public DateTimeOffset? LastSyncedAt { get; private set; }
    public int LastSyncEventCount { get; private set; }

    /// <summary>A short code of the last failure (never provider text); null unless the last run failed.</summary>
    public string? LastSyncErrorCode { get; private set; }

    /// <summary>When the provider asked to wait; a run requested before it is not started.</summary>
    public DateTimeOffset? SyncRetryAfter { get; private set; }

    private readonly List<CalendarEventLink> _eventLinks = new();
    public IReadOnlyCollection<CalendarEventLink> EventLinks => _eventLinks.AsReadOnly();

    private CalendarIntegration() : base() { }

    public static CalendarIntegration Create(Guid accountId, Guid workspaceId, Guid connectionId, string webhookPath, CalendarProvider provider, CalendarSyncDirection syncDirection, Guid createdBy, DateTimeOffset createdAt, string? externalCalendarId = null)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(workspaceId);
        Guard.NotEmpty(connectionId);
        Guard.NotNullOrWhiteSpace(webhookPath);

        var integration = new CalendarIntegration
        {
            AccountId = accountId,
            WorkspaceId = workspaceId,
            ConnectionId = connectionId,
            WebhookPath = webhookPath,
            Provider = provider,
            SyncDirection = syncDirection,
            ExternalCalendarId = string.IsNullOrWhiteSpace(externalCalendarId) ? null : externalCalendarId.Trim(),
            IsActive = true
        };

        integration.SetAuditOnCreate(createdBy, createdAt);
        integration.RaiseDomainEvent(new CalendarIntegrationConnectedDomainEvent(accountId, workspaceId, connectionId, createdAt));

        return integration;
    }

    public void Activate(Guid updatedBy, DateTimeOffset occurredAt)
    {
        EnsureNotDeleted();
        if (IsActive) return;

        var pending = PrepareAuditUpdate(updatedBy, occurredAt);
        IsActive = true;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new CalendarIntegrationActivatedDomainEvent(AccountId, WorkspaceId, Id, updatedBy, occurredAt));
    }

    public void Deactivate(Guid updatedBy, DateTimeOffset occurredAt)
    {
        EnsureNotDeleted();
        if (!IsActive) return;

        var pending = PrepareAuditUpdate(updatedBy, occurredAt);
        IsActive = false;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new CalendarIntegrationDeactivatedDomainEvent(AccountId, WorkspaceId, Id, updatedBy, occurredAt));
    }

    public void ChangeSyncDirection(CalendarSyncDirection newDirection, Guid updatedBy, DateTimeOffset occurredAt)
    {
        EnsureNotDeleted();
        if (!IsActive)
            throw new BusinessRuleException(Integrations_Calendar_CannotChangeDirectionDeactivated, "Cannot change sync direction on a deactivated calendar integration.");
        if (SyncDirection == newDirection) return;

        var pending = PrepareAuditUpdate(updatedBy, occurredAt);
        SyncDirection = newDirection;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new CalendarIntegrationSyncDirectionChangedDomainEvent(AccountId, WorkspaceId, Id, newDirection, updatedBy, occurredAt));
    }

    /// <summary>Points the binding at another provider calendar. The caller resets the read position.</summary>
    public void ChangeCalendar(string externalCalendarId, Guid updatedBy, DateTimeOffset occurredAt)
    {
        EnsureNotDeleted();
        Guard.NotNullOrWhiteSpace(externalCalendarId);
        var trimmed = externalCalendarId.Trim();
        if (ExternalCalendarId == trimmed) return;

        var pending = PrepareAuditUpdate(updatedBy, occurredAt);
        ExternalCalendarId = trimmed;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }

    /// <summary>
    /// Starts a sync run. Returns false (and changes nothing) while a run is in progress and not stale, or while the
    /// provider's wait has not passed: a second press is a no-op and answers with the run that holds the binding.
    /// </summary>
    public bool TryBeginSync(Guid runId, DateTimeOffset now, TimeSpan staleAfter)
    {
        EnsureNotDeleted();
        if (!IsActive) return false;
        if (SyncStatus == SyncStatus.InProgress && SyncStartedAt is { } started && now - started < staleAfter) return false;
        if (SyncRetryAfter is { } wait && wait > now) return false;

        SyncStatus = SyncStatus.InProgress;
        SyncRunId = runId;
        SyncStartedAt = now;
        LastSyncErrorCode = null;
        SyncRetryAfter = null;
        RaiseDomainEvent(new CalendarSyncStateChangedDomainEvent(AccountId, WorkspaceId, Id, now));
        return true;
    }

    public void CompleteSync(Guid runId, int eventCount, DateTimeOffset now)
    {
        if (SyncRunId != runId || SyncStatus != SyncStatus.InProgress) return;
        SyncStatus = SyncStatus.Completed;
        LastSyncedAt = now;
        LastSyncEventCount = eventCount;
        RaiseDomainEvent(new CalendarSyncedDomainEvent(AccountId, WorkspaceId, Id, now));
    }

    public void FailSync(Guid runId, string errorCode, DateTimeOffset? retryAfter, DateTimeOffset now)
    {
        if (SyncRunId != runId || SyncStatus != SyncStatus.InProgress) return;
        Guard.NotNullOrWhiteSpace(errorCode);
        SyncStatus = SyncStatus.Failed;
        LastSyncErrorCode = errorCode;
        SyncRetryAfter = retryAfter;
        RaiseDomainEvent(new CalendarSyncStateChangedDomainEvent(AccountId, WorkspaceId, Id, now));
    }

    public void LinkEvent(Guid internalEventId, string externalEventId, string? eTag = null)
    {
        EnsureNotDeleted();
        if (!IsActive)
            throw new BusinessRuleException(Integrations_Calendar_CannotLinkEventsDeactivated, "Cannot link events on a deactivated calendar integration.");
        Guard.NotEmpty(internalEventId);
        Guard.NotNullOrWhiteSpace(externalEventId);

        if (_eventLinks.Any(l => l.InternalEventId == internalEventId || l.ExternalEventId == externalEventId))
        {
            throw new BusinessRuleException(Integrations_Calendar_EventLinkAlreadyExists, "An event link already exists for this internal or external event.");
        }

        _eventLinks.Add(CalendarEventLink.Create(Id, internalEventId, externalEventId, eTag));
    }

    /// <summary>
    /// The Notrelix value of an item was written to the provider calendar (UC-INT-H07): the item is linked to the event written (a
    /// link the provider had removed now points at the new event), the link takes the provider's revision, and a difference the provider
    /// copy held is settled because the provider now holds the Notrelix value.
    /// </summary>
    public void RecordEventPushed(Guid internalEventId, string externalEventId, string? eTag)
    {
        EnsureNotDeleted();
        var link = _eventLinks.SingleOrDefault(l => l.InternalEventId == internalEventId);
        if (link is null) LinkEvent(internalEventId, externalEventId, eTag);
        else link.Replace(externalEventId, eTag);
    }

    /// <summary>The provider removed the event: the link is marked and the item is untouched. Returns true the first time.</summary>
    public bool MarkEventProviderDeleted(string externalEventId, DateTimeOffset at)
    {
        var link = _eventLinks.FirstOrDefault(l => l.ExternalEventId == externalEventId);
        if (link is null || link.ProviderDeletedAt is not null) return false;
        link.MarkProviderDeleted(at);
        return true;
    }

    /// <summary>Records that the provider copy differs from the Notrelix value, which stays. Returns true when this is new.</summary>
    public bool RecordEventConflict(string externalEventId, string? providerTitle, DateTime? providerDueDate, DateTimeOffset at)
    {
        var link = _eventLinks.FirstOrDefault(l => l.ExternalEventId == externalEventId);
        if (link is null || !link.RecordConflict(providerTitle, providerDueDate, at)) return false;
        RaiseDomainEvent(new CalendarConflictDetectedDomainEvent(AccountId, WorkspaceId, Id, at));
        return true;
    }

    public void UpdateEventLinkETag(Guid internalEventId, string? newETag)
    {
        EnsureNotDeleted();
        var link = _eventLinks.FirstOrDefault(l => l.InternalEventId == internalEventId);
        if (link == null)
        {
            throw new BusinessRuleException(Integrations_Calendar_EventLinkNotFound, $"No event link found for internal event '{internalEventId}'.");
        }
        link.UpdateETag(newETag);
    }

    public void Delete(Guid deletedBy, DateTimeOffset deletedAt, string? reason = null)
    {
        Guard.NotEmpty(deletedBy);
        if (IsDeleted) return;
        IsActive = false;
        var pendingDeletion = PrepareDeletion(deletedBy, deletedAt, reason);
        ApplyDeletion(pendingDeletion);
        IncrementVersion();
        RaiseDomainEvent(new CalendarIntegrationDeactivatedDomainEvent(AccountId, WorkspaceId, Id, deletedBy, deletedAt));
    }

    public void Restore(Guid restoredBy, DateTimeOffset restoredAt)
    {
        Guard.NotEmpty(restoredBy);
        if (!IsDeleted) return;
        var pendingRestore = PrepareRestore(restoredBy, restoredAt);
        ApplyRestore(pendingRestore);
        IncrementVersion();
        RaiseDomainEvent(new CalendarIntegrationActivatedDomainEvent(AccountId, WorkspaceId, Id, restoredBy, restoredAt));
    }
}
