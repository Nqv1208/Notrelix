namespace Notrelix.Application.Features.Billing.Entitlements.Services;

/// <summary>
/// Turns a failed Billing read into one retryable refusal (BIL-030). Every commercial decision runs inside it, so a consumer
/// can neither mistake a failure for "allowed" nor answer it as an unknown server error. A cancelled request stays cancelled.
/// </summary>
internal static class BillingAvailability
{
    public static async Task<T> DecideAsync<T>(Func<Task<T>> decide)
    {
        try
        {
            return await decide();
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not BillingUnavailableException)
        {
            throw new BillingUnavailableException(ex);
        }
    }
}
