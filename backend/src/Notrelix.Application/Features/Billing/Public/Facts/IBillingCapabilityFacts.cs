namespace Notrelix.Application.Features.Billing.Public.Facts;

/// <summary>
/// Producer-owned stable capability codes. Billing owns the meaning; consumers
/// never see plan tiers, subscriptions, or Domain FeatureCode instances.
/// </summary>
public static class BillingCapabilityCode
{
    public const string AutomationRule = "AUTOMATION_RULE";
    public const string MemberSeat = "MEMBER_SEAT";
    public const string GuestSeat = "GUEST_SEAT";
    public const string StorageGb = "STORAGE_GB";

    /// <summary>Custom roles are an Enterprise capability (owner decision 2026-10-31).</summary>
    public const string CustomRoles = "CUSTOM_ROLES";

    /// <summary>How many non-deleted workspaces one account may hold (owner decision 2026-12-13).</summary>
    public const string WorkspaceCount = "WORKSPACE_COUNT";

    /// <summary>How many live integration connections (every provider) one workspace may hold.</summary>
    public const string ConnectionCount = "CONNECTION_COUNT";

    /// <summary>Single sign-on is an Enterprise capability, yes or no (owner decision 2026-12-29).</summary>
    public const string Sso = "SSO";

    /// <summary>User provisioning (SCIM) is an Enterprise capability, yes or no (owner decision 2026-12-29).</summary>
    public const string Scim = "SCIM";

    /// <summary>Every capability Billing currently defines.</summary>
    public static readonly IReadOnlyList<string> All = [AutomationRule, MemberSeat, GuestSeat, StorageGb, CustomRoles, WorkspaceCount, ConnectionCount, Sso, Scim];
}

/// <summary>
/// Producer-owned capability decision for one Account/Workspace scope.
/// Only stable capability meaning crosses this seam — no PlanTier,
/// SubscriptionTier, provider status, or Billing aggregates. A fact is always an
/// answer: Billing that cannot decide throws <see cref="BillingUnavailableException"/>.
/// </summary>
public sealed record BillingCapabilityFact(
    bool IsAvailable,
    int? Limit,
    int? Used,
    int? Remaining)
{
    /// <summary>Why the capability is not available, or null when it is. Read from the four facts above; it adds none.</summary>
    public BillingRefusal? WhyRefused() => IsAvailable
        ? null
        : Limit is > 0 ? BillingRefusal.LimitReached : BillingRefusal.NotIncluded;
}

/// <summary>
/// Producer-owned public capability surface. Callers ask what a capability
/// allows — never what plan the account is on. <c>Guid.Empty</c> as the workspace asks for
/// the account alone (no workspace is chosen yet).
/// </summary>
public interface IBillingCapabilityFacts
{
    Task<BillingCapabilityFact?> GetCapabilityAsync(
        Guid accountId,
        Guid workspaceId,
        string capabilityCode,
        int requestedAmount,
        CancellationToken cancellationToken);
}
