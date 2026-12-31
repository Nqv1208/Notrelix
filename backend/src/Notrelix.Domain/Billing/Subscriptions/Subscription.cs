using Notrelix.Domain.Billing.Rules;
using Notrelix.Domain.Billing.Subscriptions.Events;
namespace Notrelix.Domain.Billing.Subscriptions;

public class Subscription : AggregateRoot, IAccountScoped
{
    public Guid AccountId { get; private set; }
    public Guid? WorkspaceId { get; private set; }
    public Guid PlanId { get; private set; }
    public SubscriptionStatus Status { get; private set; }
    public SubscriptionTier Tier { get; private set; }
    public DateTimeOffset CurrentPeriodStart { get; private set; }
    public DateTimeOffset CurrentPeriodEnd { get; private set; }
    public bool CancelAtPeriodEnd { get; private set; }

    /// <summary>
    /// When <see cref="CancelAtPeriodEnd"/> last changed: while the flag is set, when the cancellation was scheduled. It says
    /// whether a request to cancel or to resume has been answered (<c>BillingOperation.AwaitsCancellationChange</c>).
    /// </summary>
    public DateTimeOffset? CancellationChangedAt { get; private set; }

    /// <summary>
    /// The lower plan the payment provider confirmed it moves to when the period ends, and that moment. Null when no change is
    /// scheduled. <see cref="ScheduledPlanSetAt"/> is when it was confirmed: an older provider report cannot withdraw it.
    /// </summary>
    public Guid? ScheduledPlanId { get; private set; }
    public DateTimeOffset? ScheduledPlanAt { get; private set; }
    public DateTimeOffset? ScheduledPlanSetAt { get; private set; }

    /// <summary>The provider's schedule that holds a plan change. It outlives the change until it is released at the provider.</summary>
    public string? ProviderScheduleId { get; private set; }

    /// <summary>
    /// When the subscription first entered PastDue in its current run of PastDue. Set once on entry, kept by later PastDue
    /// events, cleared when the subscription returns to Active. The grace is counted from this instant, so events cannot extend it.
    /// </summary>
    public DateTimeOffset? PastDueSince { get; private set; }

    /// <summary>The provider's id of this subscription object. Null until a provider event links it to this row.</summary>
    public string? ProviderSubscriptionId { get; private set; }

    /// <summary>
    /// The provider event that was last applied to this subscription, by its provider creation time and its event id.
    /// An event that is not newer than this pair is out of order and does not change the subscription.
    /// </summary>
    public DateTimeOffset? LastAppliedProviderCreatedAt { get; private set; }
    public string? LastAppliedProviderEventId { get; private set; }

    /// <summary>The number of members the provider bills, as it last reported. Null until it did, and for a subscription it does not bill.</summary>
    public int? BilledQuantity { get; private set; }

    /// <summary>What the last applied event says about the subscription, for events of the same provider second (see <see cref="IsSupersededBy"/>).</summary>
    public int LastAppliedProviderEventRank { get; private set; }

    /// <summary>
    /// The plan families this account has already had a trial of (one trial per account per family). Written only by the
    /// bounded trial start; kept after the trial ends, so a family is never trialed twice.
    /// </summary>
    public string[] TrialedPlanFamilies { get; private set; } = [];

    private Subscription() : base() { }

    public static Subscription Create(Guid accountId, Guid planId, SubscriptionTier tier, DateTimeOffset start, DateTimeOffset end, Guid? createdBy, DateTimeOffset createdAt, Guid? workspaceId = null)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(planId);

        if (start >= end)
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_PeriodStartMustBeBeforeEnd, "Subscription period start must be before end.");

        var subscription = new Subscription
        {
            AccountId = accountId,
            WorkspaceId = workspaceId,
            PlanId = planId,
            Status = SubscriptionStatus.Active,
            Tier = tier,
            CurrentPeriodStart = start,
            CurrentPeriodEnd = end
        };

        subscription.SetAuditOnCreate(createdBy, createdAt);
        subscription.RaiseDomainEvent(new SubscriptionStartedDomainEvent(accountId, workspaceId, subscription.Id, planId, createdAt));
        return subscription;
    }

    public void ChangePlan(Guid newPlanId, Guid updatedBy, DateTimeOffset updatedAt)
    {
        Guard.NotEmpty(newPlanId);
        Guard.NotEmpty(updatedBy);

        if (Status is SubscriptionStatus.Canceled or SubscriptionStatus.Expired)
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_CannotChangePlanOfInactive, "Cannot change plan of an inactive subscription.");

        if (PlanId == newPlanId) return;

        var oldPlanId = PlanId;
        var pending = PrepareAuditUpdate(updatedBy, updatedAt);
        PlanId = newPlanId;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new SubscriptionChangedDomainEvent(AccountId, WorkspaceId, Id, oldPlanId, newPlanId, updatedAt));
    }

    /// <summary>
    /// Moves the subscription to another plan together with that plan's tier, so the tier the
    /// subscription reports always matches the plan it references.
    /// </summary>
    public void ChangePlan(Guid newPlanId, SubscriptionTier newTier, Guid updatedBy, DateTimeOffset updatedAt)
    {
        Guard.NotEmpty(newPlanId);
        Guard.NotEmpty(updatedBy);

        if (Status is SubscriptionStatus.Canceled or SubscriptionStatus.Expired)
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_CannotChangePlanOfInactive, "Cannot change plan of an inactive subscription.");

        if (PlanId == newPlanId && Tier == newTier) return;

        var oldPlanId = PlanId;
        var pending = PrepareAuditUpdate(updatedBy, updatedAt);
        PlanId = newPlanId;
        Tier = newTier;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new SubscriptionChangedDomainEvent(AccountId, WorkspaceId, Id, oldPlanId, newPlanId, updatedAt));
    }

    /// <summary>Takes over the number of members the provider reports it bills. Returns false when it is already known.</summary>
    public bool ApplyProviderQuantity(int quantity, DateTimeOffset at)
    {
        Guard.Positive(quantity);
        if (BilledQuantity == quantity) return false;

        var pending = PrepareAuditUpdate(null, at);
        BilledQuantity = quantity;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        return true;
    }

    /// <summary>
    /// Moves the subscription to the plan the provider now bills, together with that plan's tier. The provider is the actor, so
    /// no person is recorded. An ended subscription does not change plan; the same plan is a no-op. Returns true when it changed.
    /// </summary>
    public bool ApplyProviderPlan(Guid newPlanId, SubscriptionTier newTier, DateTimeOffset at)
    {
        Guard.NotEmpty(newPlanId);
        if (Status is SubscriptionStatus.Canceled or SubscriptionStatus.Expired)
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_CannotChangePlanOfInactive, "Cannot change plan of an inactive subscription.");
        if (PlanId == newPlanId && Tier == newTier) return false;

        var oldPlanId = PlanId;
        var pending = PrepareAuditUpdate(null, at);
        PlanId = newPlanId;
        Tier = newTier;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new SubscriptionChangedDomainEvent(AccountId, WorkspaceId, Id, oldPlanId, newPlanId, at));
        return true;
    }

    /// <summary>Records a plan change the provider confirmed for <paramref name="effectiveAt"/>. Another one replaces it.</summary>
    public void RecordScheduledPlan(Guid planId, DateTimeOffset effectiveAt, string providerScheduleId, Guid updatedBy, DateTimeOffset at)
    {
        Guard.NotEmpty(planId);
        Guard.NotNullOrWhiteSpace(providerScheduleId);
        Guard.NotEmpty(updatedBy);
        if (Status is SubscriptionStatus.Canceled or SubscriptionStatus.Expired)
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_CannotChangePlanOfInactive, "Cannot change plan of an inactive subscription.");

        var pending = PrepareAuditUpdate(updatedBy, at);
        ScheduledPlanId = planId;
        ScheduledPlanAt = effectiveAt;
        ScheduledPlanSetAt = at;
        ProviderScheduleId = providerScheduleId;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }

    /// <summary>
    /// Forgets the scheduled change: it took effect, was withdrawn, or the subscription ended. The provider's schedule is kept
    /// unless <paramref name="scheduleGone"/>, so it can still be released. Returns false when nothing changed.
    /// </summary>
    public bool ClearScheduledPlan(bool scheduleGone, Guid? updatedBy, DateTimeOffset at)
    {
        if (ScheduledPlanId is null && (!scheduleGone || ProviderScheduleId is null)) return false;

        var pending = PrepareAuditUpdate(updatedBy, at);
        ScheduledPlanId = null;
        ScheduledPlanAt = null;
        ScheduledPlanSetAt = null;
        if (scheduleGone) ProviderScheduleId = null;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        return true;
    }

    public void ScheduleCancellation(Guid updatedBy, DateTimeOffset occurredAt)
    {
        Guard.NotEmpty(updatedBy);
        if (CancelAtPeriodEnd) return;

        if (!SubscriptionStatusTransitions.CanScheduleCancellation(Status))
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_InvalidStatusTransition, $"Cannot schedule cancellation from status '{Status}'.");

        var pending = PrepareAuditUpdate(updatedBy, occurredAt);
        CancelAtPeriodEnd = true;
        CancellationChangedAt = occurredAt;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new SubscriptionCancellationScheduledDomainEvent(AccountId, WorkspaceId, Id, updatedBy, occurredAt));
    }

    /// <summary>Cancels the subscription now. <paramref name="updatedBy"/> is null when the lifecycle worker applies a scheduled cancellation.</summary>
    public void CancelImmediately(Guid? updatedBy, DateTimeOffset cancelledAt)
    {
        if (updatedBy is { } actor) Guard.NotEmpty(actor);
        if (Status == SubscriptionStatus.Canceled) return;

        if (!SubscriptionStatusTransitions.CanTransition(Status, SubscriptionStatus.Canceled))
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_InvalidStatusTransition, $"Cannot cancel from status '{Status}'.");

        var pending = PrepareAuditUpdate(updatedBy, cancelledAt);
        Status = SubscriptionStatus.Canceled;
        CancelAtPeriodEnd = false;
        PastDueSince = null;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new SubscriptionCanceledDomainEvent(AccountId, WorkspaceId, Id, cancelledAt));
    }

    /// <summary>Renews the term. <paramref name="updatedBy"/> is null when the lifecycle worker renews.</summary>
    public void Renew(DateTimeOffset newStart, DateTimeOffset newEnd, Guid? updatedBy, DateTimeOffset renewedAt)
    {
        if (updatedBy is { } actor) Guard.NotEmpty(actor);
        if (newStart >= newEnd)
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_PeriodStartMustBeBeforeEnd, "Renewal period start must be before end.");

        // An Incomplete subscription becomes Active only when the provider reports its first payment settled
        // (ApplyProviderState): no renewal by a person or a worker may do it.
        if (Status == SubscriptionStatus.Incomplete || !SubscriptionStatusTransitions.CanTransition(Status, SubscriptionStatus.Active))
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_InvalidStatusTransition, $"Cannot renew from status '{Status}'.");

        var pending = PrepareAuditUpdate(updatedBy, renewedAt);
        CurrentPeriodStart = newStart;
        CurrentPeriodEnd = newEnd;
        CancelAtPeriodEnd = false;
        Status = SubscriptionStatus.Active;
        PastDueSince = null;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new SubscriptionRenewedDomainEvent(AccountId, WorkspaceId, Id, newStart, newEnd, renewedAt));
    }

    /// <summary>Expires the subscription. <paramref name="updatedBy"/> is null when the lifecycle worker expires it.</summary>
    public void Expire(Guid? updatedBy, DateTimeOffset expiredAt)
    {
        if (updatedBy is { } actor) Guard.NotEmpty(actor);
        if (Status == SubscriptionStatus.Expired) return;

        if (!SubscriptionStatusTransitions.CanTransition(Status, SubscriptionStatus.Expired))
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_InvalidStatusTransition, $"Cannot expire from status '{Status}'.");

        var pending = PrepareAuditUpdate(updatedBy, expiredAt);
        Status = SubscriptionStatus.Expired;
        PastDueSince = null;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new SubscriptionExpiredDomainEvent(AccountId, WorkspaceId, Id, expiredAt));
    }

    /// <summary>
    /// Ends a trial that was not converted by the provider: the subscription moves to the given plan (the default Free plan)
    /// as an Active subscription with a new term. Only a Trialing subscription can end its trial; the status change goes
    /// through the closed transition table (Trialing to Active). The trial family stays in <see cref="TrialedPlanFamilies"/>.
    /// </summary>
    public void EndTrial(Guid fallbackPlanId, SubscriptionTier fallbackTier, DateTimeOffset newStart, DateTimeOffset newEnd, Guid? updatedBy, DateTimeOffset at)
    {
        Guard.NotEmpty(fallbackPlanId);
        if (updatedBy is { } actor) Guard.NotEmpty(actor);
        if (Status != SubscriptionStatus.Trialing || !SubscriptionStatusTransitions.CanTransition(Status, SubscriptionStatus.Active))
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_InvalidStatusTransition, $"Cannot end a trial from status '{Status}'.");
        if (newStart >= newEnd)
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_PeriodStartMustBeBeforeEnd, "Period start must be before end.");

        var oldPlanId = PlanId;
        var pending = PrepareAuditUpdate(updatedBy, at);
        Status = SubscriptionStatus.Active;
        PlanId = fallbackPlanId;
        Tier = fallbackTier;
        CurrentPeriodStart = newStart;
        CurrentPeriodEnd = newEnd;
        CancelAtPeriodEnd = false;
        PastDueSince = null;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new SubscriptionChangedDomainEvent(AccountId, WorkspaceId, Id, oldPlanId, fallbackPlanId, at));
    }

    public void MarkPastDue(Guid updatedBy, DateTimeOffset occurredAt)
    {
        Guard.NotEmpty(updatedBy);
        if (Status == SubscriptionStatus.PastDue) return;

        if (!SubscriptionStatusTransitions.CanTransition(Status, SubscriptionStatus.PastDue))
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_InvalidStatusTransition, $"Cannot mark past due from status '{Status}'.");

        var pending = PrepareAuditUpdate(updatedBy, occurredAt);
        Status = SubscriptionStatus.PastDue;
        PastDueSince ??= occurredAt;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new SubscriptionPastDueDomainEvent(AccountId, WorkspaceId, Id, occurredAt));
    }

    /// <summary>Links this row to the provider's subscription object. A row already linked to another id is refused.</summary>
    public void LinkProviderSubscription(string providerSubscriptionId, Guid? updatedBy, DateTimeOffset at)
    {
        Guard.NotNullOrWhiteSpace(providerSubscriptionId);
        if (ProviderSubscriptionId == providerSubscriptionId) return;
        if (ProviderSubscriptionId is not null)
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_InvalidStatusTransition, "Subscription is already linked to another provider subscription.");

        var pending = PrepareAuditUpdate(updatedBy, at);
        ProviderSubscriptionId = providerSubscriptionId;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }

    /// <summary>
    /// True when an event with this provider time, rank and id is not newer than the last applied event of this subscription.
    /// Order is by provider creation time, then by rank, then by event id (ordinal), so the same event always decides the same
    /// way. The provider's time has whole seconds, and one renewal reports the paid invoice and the new period in the same one:
    /// the rank puts the event that carries the whole subscription after the one that only names its invoice.
    /// </summary>
    public bool IsSupersededBy(DateTimeOffset providerCreatedAt, string providerEventId, int rank = 0)
    {
        if (LastAppliedProviderCreatedAt is not { } last || LastAppliedProviderEventId is null) return false;
        if (providerCreatedAt != last) return providerCreatedAt < last;
        if (rank != LastAppliedProviderEventRank) return rank < LastAppliedProviderEventRank;
        return string.CompareOrdinal(providerEventId, LastAppliedProviderEventId) <= 0;
    }

    /// <summary>
    /// The first instant after the grace of a PastDue subscription: the end of the UTC day <paramref name="graceDays"/> days after
    /// the first failure, so the grace covers whole days. No days means no grace. Null when the subscription is not PastDue.
    /// </summary>
    public DateTimeOffset? PastDueGraceEnd(int graceDays)
    {
        if (Status != SubscriptionStatus.PastDue || PastDueSince is not { } since) return null;
        return graceDays <= 0 ? since : new DateTimeOffset(since.UtcDateTime.Date, TimeSpan.Zero).AddDays(graceDays + 1);
    }

    /// <summary>
    /// True when the account owes a payment for longer than the grace, so nobody new may take a seat: PastDue after its grace
    /// (or with no recorded start), or Unpaid, which is where the provider leaves a subscription it stopped retrying.
    /// </summary>
    public bool RefusesNewSeats(int graceDays, DateTimeOffset now) =>
        Status == SubscriptionStatus.Unpaid
        || Status == SubscriptionStatus.PastDue && !(PastDueGraceEnd(graceDays) > now);

    /// <summary>
    /// Applies the provider's state of this subscription: the status, the period (when the provider sent one) and the cancel
    /// flag. Only a transition in the closed table is applied; anything else throws and nothing changes. Returns true when a
    /// field changed. Each change of status or of the cancel flag raises its own fact: a scheduled cancellation and the
    /// cancellation that took effect are two facts, and a repeat raises none. <paramref name="reportedAt"/> is when it happened at
    /// the provider: an overdue payment is counted from its failure, however late the report of it arrives, and never from a
    /// time that is still to come.
    /// </summary>
    public bool ApplyProviderState(
        SubscriptionStatus status,
        (DateTimeOffset Start, DateTimeOffset End)? period,
        bool cancelAtPeriodEnd,
        Guid? updatedBy,
        DateTimeOffset at,
        DateTimeOffset? reportedAt = null)
    {
        if (!SubscriptionStatusTransitions.CanTransition(Status, status))
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_InvalidStatusTransition, $"Cannot move from status '{Status}' to '{status}'.");
        if (period is { } p && p.Start >= p.End)
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_PeriodStartMustBeBeforeEnd, "Provider period start must be before end.");

        // A PastDue subscription keeps its period: events cannot move it forward while the payment is failing.
        var effective = status == SubscriptionStatus.PastDue ? null : period;
        var newStart = effective?.Start ?? CurrentPeriodStart;
        var newEnd = effective?.End ?? CurrentPeriodEnd;
        var happenedAt = reportedAt is { } reported && reported < at ? reported : at;
        DateTimeOffset? newPastDueSince = status == SubscriptionStatus.PastDue ? PastDueSince ?? happenedAt : null;
        var changed = Status != status || CurrentPeriodStart != newStart || CurrentPeriodEnd != newEnd
            || CancelAtPeriodEnd != cancelAtPeriodEnd || PastDueSince != newPastDueSince;
        if (!changed) return false;

        var previous = Status;
        var flagChanged = CancelAtPeriodEnd != cancelAtPeriodEnd;
        var pending = PrepareAuditUpdate(updatedBy, at);
        Status = status;
        CurrentPeriodStart = newStart;
        CurrentPeriodEnd = newEnd;
        CancelAtPeriodEnd = cancelAtPeriodEnd;
        if (flagChanged) CancellationChangedAt = at;
        PastDueSince = newPastDueSince;
        ApplyAuditUpdate(pending);
        IncrementVersion();

        if (previous != status) RaiseStatusFact(status, at);
        if (flagChanged && status is not (SubscriptionStatus.Canceled or SubscriptionStatus.Expired))
        {
            RaiseDomainEvent(cancelAtPeriodEnd
                ? new SubscriptionCancellationScheduledDomainEvent(AccountId, WorkspaceId, Id, updatedBy, at)
                : new SubscriptionCancellationWithdrawnDomainEvent(AccountId, WorkspaceId, Id, updatedBy, at));
        }

        return true;
    }

    private void RaiseStatusFact(SubscriptionStatus status, DateTimeOffset at)
    {
        switch (status)
        {
            case SubscriptionStatus.Active:
                RaiseDomainEvent(new SubscriptionActivatedDomainEvent(AccountId, WorkspaceId, Id, PlanId, at));
                break;
            case SubscriptionStatus.PastDue:
                RaiseDomainEvent(new SubscriptionPastDueDomainEvent(AccountId, WorkspaceId, Id, at));
                break;
            case SubscriptionStatus.Canceled:
                RaiseDomainEvent(new SubscriptionCanceledDomainEvent(AccountId, WorkspaceId, Id, at));
                break;
            case SubscriptionStatus.Expired:
                RaiseDomainEvent(new SubscriptionExpiredDomainEvent(AccountId, WorkspaceId, Id, at));
                break;
        }
    }

    /// <summary>Records the provider event that was applied, so later out-of-order events can be recognised.</summary>
    public void RecordAppliedProviderEvent(
        DateTimeOffset providerCreatedAt, string providerEventId, Guid? updatedBy, DateTimeOffset at, int rank = 0)
    {
        Guard.NotNullOrWhiteSpace(providerEventId);
        if (IsSupersededBy(providerCreatedAt, providerEventId, rank))
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_InvalidStatusTransition, "An older provider event cannot be recorded as the last applied one.");

        var pending = PrepareAuditUpdate(updatedBy, at);
        LastAppliedProviderCreatedAt = providerCreatedAt;
        LastAppliedProviderEventId = providerEventId;
        LastAppliedProviderEventRank = rank;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }
}
