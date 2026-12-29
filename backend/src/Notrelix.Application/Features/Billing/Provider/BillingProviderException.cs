namespace Notrelix.Application.Features.Billing.Provider;

/// <summary>A provider call failed and nothing was stored for it. <see cref="Retryable"/> tells the caller whether a retry may succeed.</summary>
public sealed class BillingProviderException(string code, bool retryable)
    : Exception($"The payment provider call failed: {code}.")
{
    public string Code { get; } = code;

    public bool Retryable { get; } = retryable;
}
