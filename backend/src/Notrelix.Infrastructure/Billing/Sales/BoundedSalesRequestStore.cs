using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Billing.Sales;

/// <summary>
/// Stores a contact-sales request through the owner-defined <c>ops.record_sales_request</c> function (migration 042), on the
/// application connection. The call runs with the request's session context applied first, so the function sees the account
/// and person of the request and refuses any other. The application login has no INSERT on the table.
/// </summary>
internal sealed class BoundedSalesRequestStore(ApplicationDbContext context, IRlsSessionContext rls) : ISalesRequestStore
{
    private sealed record StoredRow(Guid Id, DateTimeOffset RequestedAt, bool Created);

    public async Task<StoredSalesRequest> RecordOnceAsync(
        Guid accountId, Guid workspaceId, Guid userId, string planFamily, DateTimeOffset at, int windowDays, CancellationToken cancellationToken)
    {
        async Task<StoredRow> CallAsync(CancellationToken ct)
        {
            await rls.ApplyAsync(ct);
            return await context.Database
                .SqlQuery<StoredRow>($"""
                    SELECT id, requested_at, created
                      FROM ops.record_sales_request({accountId}, {workspaceId}, {userId}, {planFamily}, {at}, {windowDays})
                    """)
                .SingleAsync(ct);
        }

        StoredRow row;
        if (context.Database.CurrentTransaction is not null)
        {
            row = await CallAsync(cancellationToken);
        }
        else
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            row = await CallAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return new StoredSalesRequest(row.Id, row.RequestedAt, row.Created);
    }
}
