namespace Notrelix.Application.Features.Billing.Abstractions;

/// <summary>A stored contact-sales request; <paramref name="Created"/> is false when an earlier open request was returned instead.</summary>
public sealed record StoredSalesRequest(Guid Id, DateTimeOffset RequestedAt, bool Created);

/// <summary>
/// Writes a contact-sales request. The application login cannot insert into the table: the implementation calls the
/// owner-defined <c>ops.record_sales_request</c> function (migration 042) in the request's scope.
/// </summary>
public interface ISalesRequestStore
{
    Task<StoredSalesRequest> RecordOnceAsync(
        Guid accountId, Guid workspaceId, Guid userId, string planFamily, DateTimeOffset at, int windowDays, CancellationToken cancellationToken);
}
