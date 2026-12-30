using Notrelix.Application.Common.Security;
using Notrelix.Application.Features.Billing.Public.Facts;

namespace Notrelix.Application.Features.Accounts.Sso;

/// <summary>
/// Whether the Account's plan includes single sign-on. It gates only what starts or widens the use: signing in through a
/// configured provider, reading it, removing it and turning the requirement off never ask.
/// </summary>
internal static class AccountSsoPlan
{
    /// <summary>Billing that cannot answer throws <see cref="BillingUnavailableException"/>: a write is refused.</summary>
    public static async Task<bool> IsIncludedAsync(IBillingCapabilityFacts billing, Guid accountId, CancellationToken cancellationToken)
    {
        // One unit is asked for, so a plan written with a zero limit is a no too.
        var fact = await billing.GetCapabilityAsync(accountId, Guid.Empty, BillingCapabilityCode.Sso, 1, cancellationToken)
            ?? throw new BillingUnavailableException();
        return fact.IsAvailable;
    }

    public static async Task EnsureIncludedAsync(IBillingCapabilityFacts billing, Guid accountId, CancellationToken cancellationToken)
    {
        if (!await IsIncludedAsync(billing, accountId, cancellationToken))
            throw new ForbiddenException("Single sign-on is part of the Enterprise plan.", AccessDenialCodes.FeatureNotEnabled);
    }
}
