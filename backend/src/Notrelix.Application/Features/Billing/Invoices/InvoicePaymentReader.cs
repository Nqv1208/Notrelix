using Notrelix.Application.Common.Requests.Execution;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Invoices.Commands.PayInvoice;
using Notrelix.Domain.Billing.Operations;

namespace Notrelix.Application.Features.Billing.Invoices;

/// <summary>
/// What the invoice reads say about paying: which invoices wait for the result of an attempt, and whether the reader may pay. The
/// right is evaluated with the contract of <see cref="PayInvoiceCommand"/> through the one facts provider and policy engine, so the
/// flag cannot disagree with the write.
/// </summary>
public sealed class InvoicePaymentReader(
    IBillingDbContext db,
    IRequestDescriptorRegistry descriptors,
    IAccessFactsProvider factsProvider,
    IAccessPolicyEvaluator policy,
    IExecutionContextReader executionContext)
{
    /// <summary>The ids among <paramref name="invoices"/> (id and last reported failure) whose latest payment attempt has no known result.</summary>
    public async Task<HashSet<Guid>> PendingAsync(
        Guid accountId, IReadOnlyDictionary<Guid, DateTimeOffset?> invoices, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (invoices.Count == 0) return [];
        var ids = invoices.Keys.Select(id => (Guid?)id).ToList();
        var since = now - BillingOperation.SettlementWait;
        var operations = await db.BillingOperations
            .AsNoTracking()
            .Where(o => o.AccountId == accountId && o.Kind == BillingOperationKind.InvoicePayment && ids.Contains(o.InvoiceId)
                && (o.Status == BillingOperationStatus.Pending || o.RequestedAt > since))
            .ToListAsync(cancellationToken);
        return operations
            .Where(o => o.AwaitsSettlement(invoices[o.InvoiceId!.Value], now))
            .Select(o => o.InvoiceId!.Value)
            .ToHashSet();
    }

    public async Task<bool> CanPayAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var snapshot = executionContext.Snapshot
            ?? throw new SecurityMisconfigurationException("Invoice payment authorization requires the request execution context.");
        if (snapshot.WorkspaceId != workspaceId)
            throw new SecurityMisconfigurationException("Invoice payment authorization must stay in the request workspace.");

        // Authorization descriptor only: the command is never dispatched here.
        var request = new PayInvoiceCommand(workspaceId, Guid.Empty, Guid.Empty);
        var descriptor = descriptors.GetRequired(typeof(PayInvoiceCommand));
        var current = snapshot with { Resource = null };
        var facts = await factsProvider.ResolveAsync(descriptor, current, request, cancellationToken);
        return policy.Evaluate(descriptor, current, facts, request).Kind == AccessDecisionKind.Allowed;
    }
}
