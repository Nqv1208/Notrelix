using Notrelix.Application.Features.Billing.Public;
using Notrelix.Domain.Workspaces;
using BusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Features.Workspaces.Members;

/// <summary>
/// The refusal of a person who may not take a seat, one rule code and one reason on every way of joining. Someone who manages
/// members reads who can change it; an invited person never learns that the account owes money. Neither names an amount, an
/// invoice or a plan.
/// </summary>
internal static class MemberSeatRefusal
{
    /// <summary>For a person who adds, reactivates or changes the role of somebody, or who creates a workspace.</summary>
    public static BusinessRuleException Of(BillingDecision decision, bool asGuest) => Create(
        Reason(decision),
        overdue: "New members and guests are on hold because a payment of this account is overdue. An account owner can settle it in Plans and billing.",
        full: asGuest
            ? "Every guest seat of this account's plan is in use. An account owner can upgrade the plan, or free a seat by removing a guest."
            : "Every member seat of this account's plan is in use. An account owner can upgrade the plan, or free a seat by removing a member.",
        notIncluded: $"This account's plan has no {(asGuest ? "guest" : "member")} seats. An account owner can upgrade the plan.");

    /// <summary>For the invited person. The invitation stays pending and works once a seat is free.</summary>
    public static BusinessRuleException OfInvitation(BillingDecision decision, bool asGuest)
    {
        var full = $"The {(asGuest ? "guest" : "member")} limit of this account's plan has been reached. Ask an account owner to upgrade the plan.";
        return Create(
            Reason(decision),
            overdue: "This workspace is not taking new people right now. Your invitation stays valid until it expires: ask the person who invited you when to try again.",
            full: full,
            notIncluded: full);
    }

    private static BillingRefusal Reason(BillingDecision decision) =>
        decision.Refusal ?? throw new InvalidOperationException("Only a refused seat has a refusal.");

    private static BusinessRuleException Create(BillingRefusal reason, string overdue, string full, string notIncluded) => new(
        reason == BillingRefusal.PaymentOverdue
            ? WorkspaceRuleCodes.Workspaces_Member_SeatsOnHold
            : WorkspaceRuleCodes.Workspaces_Member_SeatUnavailable,
        reason switch
        {
            BillingRefusal.PaymentOverdue => overdue,
            BillingRefusal.NotIncluded => notIncluded,
            _ => full,
        },
        BillingRefusalReasons.Details(reason));
}
