using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Application.Features.Billing.Public;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Billing.Public.Seats;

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

    public Task<BillingDecision> AdmitAsync(
        Guid accountId, Guid? workspaceId, Guid userId, bool asGuest, CancellationToken cancellationToken) =>
        BillingAvailability.DecideAsync(() => DecideAsync(accountId, workspaceId, userId, asGuest, cancellationToken));

    private async Task<BillingDecision> DecideAsync(
        Guid accountId, Guid? workspaceId, Guid userId, bool asGuest, CancellationToken cancellationToken)
    {
        // The check and the membership write share one transaction: take the account's lock first.
        await _usage.LockSeatAdmissionAsync(accountId, cancellationToken);

        if (await _usage.HasSeatAsync(accountId, workspaceId, userId, asGuest, cancellationToken))
            return BillingDecision.Allowed;

        // An overdue account takes nobody new, whatever its plan or its granted limits leave free.
        if (await _overdue.RefusesNewSeatsAsync(accountId, cancellationToken))
            return BillingDecision.Refused(BillingRefusal.PaymentOverdue);

        var fact = await _facts.GetCapabilityAsync(
            accountId,
            workspaceId ?? Guid.Empty,
            asGuest ? BillingCapabilityCode.GuestSeat : BillingCapabilityCode.MemberSeat,
            requestedAmount: 1,
            cancellationToken) ?? throw new BillingUnavailableException();

        return fact.WhyRefused() is { } refusal ? BillingDecision.Refused(refusal) : BillingDecision.Allowed;
    }
}
