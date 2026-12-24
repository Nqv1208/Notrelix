using Notrelix.Application.Features.Billing.Public.Seats;
using Notrelix.Domain.Workspaces;
using BusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Features.Workspaces.Members;

/// <summary>
/// The refusal a person who manages members gets when Billing admits nobody more. It names who can change that, never an amount,
/// an invoice or a plan.
/// </summary>
internal static class MemberSeatRefusal
{
    public static BusinessRuleException Of(BillingSeatRefusal reason) => reason == BillingSeatRefusal.PaymentOverdue
        ? new BusinessRuleException(
            WorkspaceRuleCodes.Workspaces_Member_SeatsOnHold,
            "New members and guests are on hold because a payment of this account is overdue. An account owner can settle it in Plans and billing.")
        : new BusinessRuleException(
            WorkspaceRuleCodes.Workspaces_Member_SeatUnavailable,
            "No seat of this account's plan is available for this role.");
}
