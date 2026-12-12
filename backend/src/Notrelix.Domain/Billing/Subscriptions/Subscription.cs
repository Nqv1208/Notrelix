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
    /// When the subscription first entered PastDue in its current run of PastDue. Set once on entry, kept by later PastDue
    /// events, cleared when the subscription returns to Active. The paid plan of a PastDue subscription ends a fixed grace
    /// after this instant, so it cannot be extended by events.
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

    public void ScheduleCancellation(Guid updatedBy, DateTimeOffset occurredAt)
    {
        Guard.NotEmpty(updatedBy);
        if (CancelAtPeriodEnd) return;

        if (!SubscriptionStatusTransitions.CanScheduleCancellation(Status))
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_InvalidStatusTransition, $"Cannot schedule cancellation from status '{Status}'.");

        var pending = PrepareAuditUpdate(updatedBy, occurredAt);
        CancelAtPeriodEnd = true;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new SubscriptionCancellationScheduledDomainEvent(AccountId, WorkspaceId, Id, updatedBy, occurredAt));
    }

    public void CancelImmediately(Guid updatedBy, DateTimeOffset cancelledAt)
    {
        Guard.NotEmpty(updatedBy);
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

        if (!SubscriptionStatusTransitions.CanTransition(Status, SubscriptionStatus.Active))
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
    /// True when an event with this provider time and id is not newer than the last applied event of this subscription.
    /// Order is by provider creation time, then by event id (ordinal), so the same event always decides the same way.
    /// </summary>
    public bool IsSupersededBy(DateTimeOffset providerCreatedAt, string providerEventId)
    {
        if (LastAppliedProviderCreatedAt is not { } last || LastAppliedProviderEventId is null) return false;
        if (providerCreatedAt != last) return providerCreatedAt < last;
        return string.CompareOrdinal(providerEventId, LastAppliedProviderEventId) <= 0;
    }

    /// <summary>
    /// Applies the provider's state of this subscription: the status, the period (when the provider sent one) and the cancel
    /// flag. Only a transition in the closed table is applied; anything else throws and nothing changes. Returns true when a
    /// field changed.
    /// </summary>
    public bool ApplyProviderState(
        SubscriptionStatus status,
        (DateTimeOffset Start, DateTimeOffset End)? period,
        bool cancelAtPeriodEnd,
        Guid? updatedBy,
        DateTimeOffset at)
    {
        if (!SubscriptionStatusTransitions.CanTransition(Status, status))
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_InvalidStatusTransition, $"Cannot move from status '{Status}' to '{status}'.");
        if (period is { } p && p.Start >= p.End)
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_PeriodStartMustBeBeforeEnd, "Provider period start must be before end.");

        // A PastDue subscription keeps its period: events cannot move it forward while the payment is failing.
        var effective = status == SubscriptionStatus.PastDue ? null : period;
        var newStart = effective?.Start ?? CurrentPeriodStart;
        var newEnd = effective?.End ?? CurrentPeriodEnd;
        DateTimeOffset? newPastDueSince = status == SubscriptionStatus.PastDue ? PastDueSince ?? at : null;
        var changed = Status != status || CurrentPeriodStart != newStart || CurrentPeriodEnd != newEnd
            || CancelAtPeriodEnd != cancelAtPeriodEnd || PastDueSince != newPastDueSince;
        if (!changed) return false;

        var pending = PrepareAuditUpdate(updatedBy, at);
        Status = status;
        CurrentPeriodStart = newStart;
        CurrentPeriodEnd = newEnd;
        CancelAtPeriodEnd = cancelAtPeriodEnd;
        PastDueSince = newPastDueSince;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        return true;
    }

    /// <summary>Records the provider event that was applied, so later out-of-order events can be recognised.</summary>
    public void RecordAppliedProviderEvent(DateTimeOffset providerCreatedAt, string providerEventId, Guid? updatedBy, DateTimeOffset at)
    {
        Guard.NotNullOrWhiteSpace(providerEventId);
        if (IsSupersededBy(providerCreatedAt, providerEventId))
            throw new BusinessRuleException(BillingRuleCodes.Billing_Subscription_InvalidStatusTransition, "An older provider event cannot be recorded as the last applied one.");

        var pending = PrepareAuditUpdate(updatedBy, at);
        LastAppliedProviderCreatedAt = providerCreatedAt;
        LastAppliedProviderEventId = providerEventId;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }
}
