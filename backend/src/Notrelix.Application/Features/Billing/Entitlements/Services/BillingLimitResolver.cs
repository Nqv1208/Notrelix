using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Domain.Billing.Entitlements;
using Notrelix.Domain.Billing.Plans;

namespace Notrelix.Application.Features.Billing.Entitlements.Services;

/// <summary>What an account may use of one capability: not included at all, unlimited, or up to a number.</summary>
public readonly record struct BillingLimit(bool IsIncluded, int? Max)
{
    public static BillingLimit NotIncluded { get; } = new(false, null);
    public static BillingLimit Unlimited { get; } = new(true, null);
}

/// <summary>
/// The one place that reads a limit: an explicit grant of the account or workspace first, the plan the account is on otherwise.
/// It reads no usage, so a caller that counts in its own unit (storage counts bytes) does not count twice.
/// </summary>
public sealed class BillingLimitResolver
{
    private readonly IBillingDbContext _context;
    private readonly IDateTimeProvider _clock;
    private readonly BillingPlanResolver _planResolver;

    public BillingLimitResolver(IBillingDbContext context, IDateTimeProvider clock, BillingPlanResolver planResolver)
    {
        _context = context;
        _clock = clock;
        _planResolver = planResolver;
    }

    public async Task<BillingLimit> ResolveAsync(
        Guid accountId, Guid workspaceId, string capabilityCode, CancellationToken cancellationToken)
    {
        var entitlement = await ResolveApplicableEntitlementAsync(
            accountId, workspaceId, capabilityCode, _clock.UtcNow, cancellationToken);

        if (entitlement is null)
        {
            // No explicit grant: the plan the account is on is the base entitlement.
            var plan = await _planResolver.ResolveAsync(accountId, cancellationToken);
            return plan.TryGetLimit(capabilityCode.Trim().ToUpperInvariant(), out var planLimit)
                ? new BillingLimit(true, planLimit)
                : BillingLimit.NotIncluded;
        }

        // BILL-LIMIT-001: explicit unlimited is quantified differently from a
        // zero numeric limit. Zero capacity and unlimited are distinct; only the
        // IsUnlimited representation grants unbounded access.
        return entitlement.IsUnlimited ? BillingLimit.Unlimited : new BillingLimit(entitlement.Limit > 0, entitlement.Limit);
    }

    /// <summary>
    /// Resolves the single applicable entitlement for an Account/Workspace/
    /// capability combination. The applicable set is reduced BEFORE any
    /// ordering/Take(1): status must be Active and expiry must be in the future,
    /// so an expired Workspace grant can never shadow a valid Account grant.
    /// Within the applicable set a workspace-targeted entitlement wins over an
    /// account-scoped entitlement; within the same scope the newest grant wins
    /// (CreatedAt descending, then Id) so the choice is deterministic and never
    /// an arbitrary first row. TAC-BI-001 pins this precedence rule. Feature is
    /// a converter-mapped value object, so translation relies on value-object
    /// equality (e.Feature == FeatureCode.Create(...)) rather than member access.
    /// </summary>
    private async Task<Entitlement?> ResolveApplicableEntitlementAsync(
        Guid accountId,
        Guid workspaceId,
        string capabilityCode,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var candidates = await _context.Entitlements
            .Where(e => e.AccountId == accountId
                && e.Feature == FeatureCode.Create(capabilityCode)
                && e.Status == EntitlementStatus.Active
                && (e.ExpiresAt == null || e.ExpiresAt > now)
                && (e.TargetScope == EntitlementTargetScope.Account
                    || (e.TargetScope == EntitlementTargetScope.Workspace && e.TargetWorkspaceId == workspaceId)))
            .OrderBy(e => e.TargetScope == EntitlementTargetScope.Workspace ? 0 : 1)
            .ThenByDescending(e => e.CreatedAt)
            .ThenByDescending(e => e.Id)
            .Take(1)
            .ToListAsync(cancellationToken);

        return candidates.SingleOrDefault();
    }
}
