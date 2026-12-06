using Notrelix.Application.Features.Integrations.Public.Commands;

namespace Notrelix.Application.Features.Integrations.Connections;

/// <summary>
/// What a provider call came to, in one closed set for every adapter (UC-INT-J01; integrations.md §103). An adapter
/// translates the provider's status, timeout or error code into one of these and nothing else leaves Integrations: never
/// the provider's raw text.
/// </summary>
public enum ProviderOutcome
{
    /// <summary>The provider accepted the call (2xx).</summary>
    Success,

    /// <summary>Another attempt may fix it (5xx, 408, a timeout, a refused connection).</summary>
    Retryable,

    /// <summary>Another attempt cannot fix it (other 4xx, a refused address).</summary>
    Terminal,

    /// <summary>The provider asked to slow down (429, 425).</summary>
    RateLimited,

    /// <summary>The credential was refused (401, 403): the connection needs a new grant.</summary>
    AuthorizationFailed,

    /// <summary>The call may or may not have been processed; a blind retry could repeat it.</summary>
    UnknownOutcome,
}

public static class ProviderOutcomes
{
    public static ProviderOutcome FromHttpStatus(int status) => status switch
    {
        >= 200 and < 300 => ProviderOutcome.Success,
        401 or 403 => ProviderOutcome.AuthorizationFailed,
        429 or 425 => ProviderOutcome.RateLimited,
        408 or >= 500 => ProviderOutcome.Retryable,
        _ => ProviderOutcome.Terminal,
    };

    /// <summary>A failure another attempt may fix: Retryable and RateLimited (the rate-limited one after the provider's wait).</summary>
    public static bool MayRetry(this ProviderOutcome outcome) => outcome is ProviderOutcome.Retryable or ProviderOutcome.RateLimited;

    public static ProviderOutcome FromN8n(N8nWebhookOutcome outcome) => outcome switch
    {
        N8nWebhookOutcome.Succeeded => ProviderOutcome.Success,
        N8nWebhookOutcome.RetryableFailure => ProviderOutcome.Retryable,
        N8nWebhookOutcome.TerminalFailure => ProviderOutcome.Terminal,
        _ => ProviderOutcome.UnknownOutcome,
    };
}
