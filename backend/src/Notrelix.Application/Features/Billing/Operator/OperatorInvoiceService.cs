using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Events;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Application.Features.Operators.Public.Audit;
using Notrelix.Domain.Billing.Payments;

namespace Notrelix.Application.Features.Billing.Operator;

public sealed record OperatorInvoiceDto(
    Guid Id, string Number, string Status, decimal Total, decimal Credited, string Currency, DateTimeOffset? IssuedAt, long Version);

/// <summary>
/// What the platform operator may do to an issued invoice: void one that is not paid, or credit a paid one. The original stays.
/// The operation id is the idempotency key, and the provider is asked what it already holds before anything is sent, so a
/// repeat after a lost answer adopts what was done instead of doing it again.
/// </summary>
public sealed class OperatorInvoiceService(
    IBillingDbContext context,
    IBillingInvoiceProvider invoices,
    IBillingInvoiceCorrectionProvider corrections,
    IOperatorAuditTrail audit,
    IOperatorChangeCommit commit,
    IOperatorOperationLedger ledger,
    IOperatorBillingHistory history,
    IDateTimeProvider clock)
{
    private const string VoidAction = "invoice.void";
    private const string CreditAction = "invoice.credit";

    public async Task<IReadOnlyList<OperatorInvoiceDto>> ListAsync(Guid accountId, CancellationToken cancellationToken) =>
        (await context.Invoices.AsNoTracking()
            .Where(i => i.AccountId == accountId)
            .OrderByDescending(i => i.IssuedAt).ThenByDescending(i => i.Id)
            .Take(50).ToListAsync(cancellationToken))
        .Select(ToDto).ToList();

    public async Task<OperatorInvoiceDto> VoidAsync(
        Guid accountId, Guid invoiceId, string? reason, long expectedVersion, Guid operationId, CancellationToken cancellationToken)
    {
        var request = $"{invoiceId:D}|{expectedVersion}|{reason?.Trim()}";
        var (invoice, done) = await BeginAsync(
            accountId, invoiceId, VoidAction, request, reason, expectedVersion, operationId,
            i => i.IsPayable ? null : "Only an invoice that is not paid can be voided. Credit a paid one.",
            cancellationToken);
        if (done) return ToDto(invoice);

        var state = Require(await invoices.GetInvoiceStateAsync(invoice.ProviderInvoiceId!, cancellationToken));
        if (state.Status != "void")
        {
            if (state.Status is not ("open" or "uncollectible"))
                throw new ConflictException($"The payment provider shows this invoice as {state.Status}, so it cannot be voided.");
            Require(await corrections.VoidInvoiceAsync(
                $"notrelix-operator-void-{operationId:D}", invoice.ProviderInvoiceId!, cancellationToken));
        }

        var before = new { status = invoice.Status.ToString(), version = invoice.Version };
        invoice.Void(clock.UtcNow);
        history.RecordInvoiceChange(accountId, $"Notrelix voided invoice {invoice.Number}.", clock.UtcNow);
        audit.Record(new OperatorAuditRecord(
            VoidAction, "invoice", invoice.Id, accountId, reason ?? string.Empty,
            before, new { status = invoice.Status.ToString(), version = invoice.Version }));
        return await CompleteAsync(operationId, invoice, cancellationToken);
    }

    public async Task<OperatorInvoiceDto> CreditAsync(
        Guid accountId, Guid invoiceId, decimal amount, string? reason, long expectedVersion, Guid operationId,
        CancellationToken cancellationToken)
    {
        var request = $"{invoiceId:D}|{amount.ToString(System.Globalization.CultureInfo.InvariantCulture)}|{expectedVersion}|{reason?.Trim()}";
        var (invoice, done) = await BeginAsync(
            accountId, invoiceId, CreditAction, request, reason, expectedVersion, operationId,
            i => i.Status != InvoiceStatus.Paid ? "Only a paid invoice can be credited. Void one that is not paid."
                : amount <= 0 || amount > i.Amount.Amount - i.CreditedAmount ? "The amount must be above zero and at most what is not yet credited."
                : null,
            cancellationToken);
        if (done) return ToDto(invoice);

        var unit = new CurrencyUnit(invoice.Amount.Currency);
        var minor = unit.ToMinor(amount) ?? throw new ConflictException($"{invoice.Amount.Currency} has no such fraction.");
        var notes = Require(await corrections.ListCreditNotesAsync(invoice.ProviderInvoiceId!, cancellationToken))
            .Items.Where(n => !n.Voided).ToList();
        var credited = notes.Sum(n => n.AmountMinor);
        if (notes.All(n => n.OperationId != operationId))
        {
            // Nothing is sent on an invoice that is not as the operator saw it, not even for a repeat.
            if (invoice.Version != expectedVersion)
                throw new ConflictException("The invoice was changed by someone else. Reload and retry.");
            if (unit.ToMajor(credited) != invoice.CreditedAmount)
            {
                // An earlier credit whose answer was lost, or one made at the provider: show it, and let the operator decide again.
                invoice.RecordCredit(unit.ToMajor(credited), clock.UtcNow);
                history.RecordInvoiceChange(accountId, $"The credit on invoice {invoice.Number} was updated from the payment provider.", clock.UtcNow);
                await commit.CommitAsync(cancellationToken);
                throw new ConflictException(
                    "The payment provider already holds credit for this invoice that was not shown here. Nothing was sent. Reload and check the credited amount.");
            }

            if (unit.ToMajor(credited + minor) > invoice.Amount.Amount)
                throw new ConflictException("The payment provider already holds credit that leaves less than this amount.");
            var created = Require(await corrections.CreateCreditNoteAsync(
                new CreateProviderCreditNote(
                    $"notrelix-operator-credit-{operationId:D}", invoice.ProviderInvoiceId!, minor, operationId),
                cancellationToken));
            credited += created.AmountMinor;
        }

        var before = new { credited = invoice.CreditedAmount, version = invoice.Version };
        invoice.RecordCredit(unit.ToMajor(credited), clock.UtcNow);
        history.RecordInvoiceChange(accountId, $"Notrelix credited invoice {invoice.Number}.", clock.UtcNow);
        audit.Record(new OperatorAuditRecord(
            CreditAction, "invoice", invoice.Id, accountId, reason ?? string.Empty,
            before, new { credited = invoice.CreditedAmount, amount, version = invoice.Version }));
        return await CompleteAsync(operationId, invoice, cancellationToken);
    }

    /// <summary>
    /// Stores the operation before the provider is called, so a repeat is known as a repeat even when the first try ended
    /// without an answer. A first try is checked against what the operator saw; a repeat only finishes what it started.
    /// </summary>
    private async Task<(Invoice Invoice, bool Done)> BeginAsync(
        Guid accountId, Guid invoiceId, string action, string request, string? reason, long expectedVersion, Guid operationId,
        Func<Invoice, string?> refusal, CancellationToken cancellationToken)
    {
        if (operationId == Guid.Empty)
            throw new Notrelix.Application.Common.Exceptions.ValidationException("An operation id is required.");
        // Before the provider is called: the audit refuses a bad reason, and by then the money would have moved.
        OperatorAuditRecord.EnsureReason(reason);

        var prior = await ledger.FindAsync(operationId, cancellationToken);
        if (prior is not null && (prior.Action != action || prior.Request != request))
            throw new ConflictException("This operation id is already used for another request.");

        var invoice = await context.Invoices.FirstOrDefaultAsync(i => i.Id == invoiceId && i.AccountId == accountId, cancellationToken)
            ?? throw new NotFoundException(nameof(Invoice), invoiceId);
        if (prior?.ResultJson is not null) return (invoice, true);

        if (invoice.ProviderInvoiceId is null)
            throw new ConflictException("The payment provider did not issue this invoice.");
        if (prior is null)
        {
            if (invoice.Version != expectedVersion)
                throw new ConflictException("The invoice was changed by someone else. Reload and retry.");
            if (refusal(invoice) is { } why) throw new ConflictException(why);
            ledger.Record(operationId, action, request);
            await commit.CommitAsync(cancellationToken);
        }

        return (invoice, false);
    }

    private async Task<OperatorInvoiceDto> CompleteAsync(Guid operationId, Invoice invoice, CancellationToken cancellationToken)
    {
        await commit.CommitAsync(cancellationToken);
        var answer = ToDto(invoice);
        await ledger.CompleteAsync(operationId, answer, cancellationToken);
        return answer;
    }

    private static T Require<T>(BillingProviderResult<T> result) => result.Succeeded
        ? result.Value!
        : throw new ConflictException(
            $"The payment provider did not confirm the change ({result.ErrorCode}). Repeat the same action: it asks the provider before sending anything again.");

    private static OperatorInvoiceDto ToDto(Invoice i) => new(
        i.Id, i.Number, i.Status.ToString(), i.Amount.Amount, i.CreditedAmount, i.Amount.Currency, i.IssuedAt, i.Version);
}
