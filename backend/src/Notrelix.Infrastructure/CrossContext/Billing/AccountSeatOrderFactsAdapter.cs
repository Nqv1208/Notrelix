using Notrelix.Application.Features.Workspaces.Public.Members;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.CrossContext.Billing;

/// <summary>Workspaces-owned implementation of the seat order, over the definer function of 061_billing_over_limit.sql.</summary>
public sealed class AccountSeatOrderFactsAdapter(ApplicationDbContext context) : IAccountSeatOrderFacts
{
    public async Task<IReadOnlyList<Guid?>> ListAsync(
        Guid accountId, Guid workspaceId, bool guests, CancellationToken cancellationToken) =>
        await context.Database
            .SqlQuery<Guid?>($"SELECT user_id AS \"Value\" FROM ops.billing_seat_order({accountId}, {workspaceId}, {guests})")
            .ToListAsync(cancellationToken);
}
