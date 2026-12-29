namespace Notrelix.Domain.Billing.Operations;

public enum BillingOperationStatus
{
    /// <summary>Stored, waiting for the worker or being retried. No hosted link yet.</summary>
    Pending,

    /// <summary>The provider answered and the hosted link is stored.</summary>
    Succeeded,

    /// <summary>The provider refused the request, or it cannot be made. Final; a new operation is needed.</summary>
    Failed,

    /// <summary>The provider did not settle the request after every allowed attempt. Final: no blind retry.</summary>
    Unknown
}
