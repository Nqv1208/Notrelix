using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;

namespace Notrelix.Application.Features.Billing.Invoices.Queries.GetInvoice;

/// <summary>One issued invoice of the account with its stored lines. An invoice of another account is not found, like an unknown id.</summary>
public sealed record GetInvoiceQuery(Guid WorkspaceId, Guid InvoiceId)
    : IQuery<Result<InvoiceDetailDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class GetInvoiceQueryHandler(
    IBillingDbContext db,
    InvoicePaymentReader payments,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock)
    : IRequestHandler<GetInvoiceQuery, Result<InvoiceDetailDto>>
{
    public async Task<Result<InvoiceDetailDto>> Handle(GetInvoiceQuery request, CancellationToken cancellationToken)
    {
        var accountId = requestContext.RequireAccountId();
        var invoice = await db.Invoices
            .AsNoTracking()
            .Include(i => i.Lines)
            .SingleOrDefaultAsync(i => i.Id == request.InvoiceId && i.AccountId == accountId && i.IssuedAt != null, cancellationToken);
        if (invoice is null) return Result<InvoiceDetailDto>.Failure(InvoiceErrors.NotFound);

        var now = clock.UtcNow;
        var pending = invoice.IsPayable && (await payments.PendingAsync(
            accountId, new Dictionary<Guid, DateTimeOffset?> { [invoice.Id] = invoice.LastPaymentFailedAt }, now, cancellationToken)).Count > 0;
        var canPay = invoice.IsPayable && !pending && await payments.CanPayAsync(request.WorkspaceId, cancellationToken);

        return Result<InvoiceDetailDto>.Success(new InvoiceDetailDto(
            invoice.Id,
            invoice.Number,
            invoice.Status.ToString(),
            invoice.IsOverdueAt(now),
            invoice.IssuedAt!.Value,
            invoice.DueAt,
            invoice.PaidAt,
            invoice.LastPaymentFailedAt,
            pending,
            canPay,
            invoice.Amount.Currency,
            invoice.Amount.Amount,
            invoice.AmountDue ?? invoice.Amount.Amount,
            invoice.Subtotal,
            invoice.Discount,
            invoice.Tax,
            invoice.BuyerName,
            invoice.BuyerTaxId,
            invoice.Lines
                .OrderBy(l => l.Position)
                .Select(l => new InvoiceLineDto(l.Description, l.Quantity, l.UnitAmount, l.Amount, l.PeriodStart, l.PeriodEnd))
                .ToList(),
            invoice.LinesTruncated,
            invoice.CreditedAmount));
    }
}
