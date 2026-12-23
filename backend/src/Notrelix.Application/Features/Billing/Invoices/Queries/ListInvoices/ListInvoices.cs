using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;

namespace Notrelix.Application.Features.Billing.Invoices.Queries.ListInvoices;

/// <summary>
/// The issued invoices of the account, newest first, in pages. The account comes from the request scope; a draft the provider has
/// not issued is not an invoice yet and is never listed.
/// </summary>
public sealed record ListInvoicesQuery(Guid WorkspaceId, string? Cursor = null, int? Limit = null)
    : IQuery<Result<CursorPage<InvoiceListItemDto>>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class ListInvoicesQueryHandler(
    IBillingDbContext db,
    InvoicePaymentReader payments,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock)
    : IRequestHandler<ListInvoicesQuery, Result<CursorPage<InvoiceListItemDto>>>
{
    public async Task<Result<CursorPage<InvoiceListItemDto>>> Handle(ListInvoicesQuery request, CancellationToken cancellationToken)
    {
        var accountId = requestContext.RequireAccountId();
        var limit = TimeCursor.ClampLimit(request.Limit);
        var invoices = db.Invoices.AsNoTracking().Where(i => i.AccountId == accountId && i.IssuedAt != null);
        if (TimeCursor.Decode(request.Cursor) is { } after)
            invoices = invoices.Where(i => i.IssuedAt < after.At || (i.IssuedAt == after.At && i.Id.CompareTo(after.Id) < 0));

        var rows = await invoices
            .OrderByDescending(i => i.IssuedAt).ThenByDescending(i => i.Id)
            .Take(limit + 1)
            .Select(i => new
            {
                Invoice = i,
                First = i.Lines.OrderBy(l => l.Position).FirstOrDefault(),
                Count = i.Lines.Count,
            })
            .ToListAsync(cancellationToken);

        var now = clock.UtcNow;
        var unpaid = rows.Where(r => r.Invoice.IsPayable).ToDictionary(r => r.Invoice.Id, r => r.Invoice.LastPaymentFailedAt);
        var pending = await payments.PendingAsync(accountId, unpaid, now, cancellationToken);
        var mayPay = unpaid.Count > 0 && await payments.CanPayAsync(request.WorkspaceId, cancellationToken);

        var page = TimeCursor.Page(rows, limit, r => (r.Invoice.IssuedAt!.Value, r.Invoice.Id));
        return Result<CursorPage<InvoiceListItemDto>>.Success(new CursorPage<InvoiceListItemDto>(
            page.Items.Select(r => new InvoiceListItemDto(
                r.Invoice.Id,
                r.Invoice.Number,
                r.Invoice.Status.ToString(),
                r.Invoice.IsOverdueAt(now),
                r.Invoice.IssuedAt!.Value,
                r.Invoice.DueAt,
                r.Invoice.PaidAt,
                r.Invoice.LastPaymentFailedAt,
                pending.Contains(r.Invoice.Id),
                mayPay && r.Invoice.IsPayable && !pending.Contains(r.Invoice.Id),
                r.Invoice.Amount.Amount,
                r.Invoice.Amount.Currency,
                r.First?.Description,
                r.First?.Quantity,
                r.First?.PeriodStart,
                r.First?.PeriodEnd,
                r.Count)),
            page.NextCursor));
    }
}
