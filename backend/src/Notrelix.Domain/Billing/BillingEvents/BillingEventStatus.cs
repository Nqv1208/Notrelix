namespace Notrelix.Domain.Billing.BillingEvents;

public enum BillingEventStatus
{
    /// <summary>Stored, not yet applied to billing state.</summary>
    Received,

    /// <summary>Applied to billing state (the stored value predates the name "Applied").</summary>
    Processed,

    /// <summary>Not applied: an error or an invalid transition. Kept for diagnosis; not retried automatically.</summary>
    Failed,

    /// <summary>Kept and acknowledged, with no state change: its type has no mapping.</summary>
    Ignored,

    /// <summary>An older event for a subscription that a newer applied event already covers. Kept; no state change.</summary>
    Superseded,

    /// <summary>Waiting for the object it refers to (for example a subscription not yet linked). Retried with a cap.</summary>
    Parked
}
