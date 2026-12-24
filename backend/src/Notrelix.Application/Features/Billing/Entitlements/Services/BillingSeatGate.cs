using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Billing.Public.Seats;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Plans;

namespace Notrelix.Application.Features.Billing.Entitlements.Services;

public sealed class BillingSeatGate : IBillingSeatGate
{
    private readonly IBillingCapabilityFacts _facts;
    private readonly IBillingUsageReader _usage;
    private readonly BillingOverdueReader _overdue;

    public BillingSeatGate(IBillingCapabilityFacts facts, IBillingUsageReader usage, BillingOverdueReader overdue)
    {
        _facts = facts;
        _usage = usage;
        _overdue = overdue;
    }

    public async Task<bool> CanAdmitAsync(
        Guid accountId, Guid workspaceId, Guid userId, bool asGuest, CancellationToken cancellationToken)
    {
        // The check and the membership insert share one transaction: take the account's lock first.
        await _usage.LockSeatAdmissionAsync(accountId, cancellationToken);

        if (await _usage.HasSeatAsync(accountId, workspaceId, userId, asGuest, cancellationToken))
            return true;

        return await HasFreeSeatAsync(accountId, workspaceId, asGuest, cancellationToken);
    }

    public async Task<bool> HasFreeSeatAsync(
        Guid accountId, Guid workspaceId, bool asGuest, CancellationToken cancellationToken)
    {
        // An overdue account takes nobody new, whatever its plan or its granted limits leave free.
        if (await _overdue.RefusesNewSeatsAsync(accountId, cancellationToken)) return false;

        var fact = await _facts.GetCapabilityAsync(
            accountId,
            workspaceId,
            asGuest ? BillingCapabilityCode.GuestSeat : BillingCapabilityCode.MemberSeat,
            requestedAmount: 1,
            cancellationToken);

        return fact is { IsAvailable: true };
    }

    public async Task<BillingSeatRefusal> ExplainRefusalAsync(Guid accountId, CancellationToken cancellationToken) =>
        await _overdue.RefusesNewSeatsAsync(accountId, cancellationToken)
            ? BillingSeatRefusal.PaymentOverdue
            : BillingSeatRefusal.NoFreeSeat;
}
