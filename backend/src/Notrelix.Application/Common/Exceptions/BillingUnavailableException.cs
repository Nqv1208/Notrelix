namespace Notrelix.Application.Common.Exceptions;

/// <summary>
/// Billing could not say what the account's plan allows, so the request is refused (fail closed) with a
/// retryable 503 instead of being let through.
/// </summary>
public sealed class BillingUnavailableException : Exception
{
    public BillingUnavailableException(Exception? inner = null)
        : base("The plan limit could not be checked.", inner)
    {
    }
}
