using System.Security.Cryptography;
using System.Text;
using Notrelix.Application.Features.Billing.Public.Facts;

namespace Notrelix.Application.Features.Accounts.Scim;

/// <summary>The bearer token of a directory: shown once, kept only as its SHA-256 digest (it is 256 random bits).</summary>
public static class ScimTokens
{
    public const string Prefix = "scim_";
    public const int MaxLength = 128;

    public static string Create() => Prefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

/// <summary>Directory provisioning is Enterprise only. It gates turning it on and provisioning people, never removing them.</summary>
internal static class AccountScimPlan
{
    public static async Task<bool> IsIncludedAsync(IBillingCapabilityFacts billing, Guid accountId, CancellationToken cancellationToken)
    {
        var fact = await billing.GetCapabilityAsync(accountId, Guid.Empty, BillingCapabilityCode.Scim, 1, cancellationToken)
            ?? throw new BillingUnavailableException();
        return fact.IsAvailable;
    }
}
