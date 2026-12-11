using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Accounts.Audit;

namespace Notrelix.Infrastructure.Billing.Provisioning;

/// <summary>The Account-context side of billing's port: reads account existence and writes the admin audit entry.</summary>
internal sealed class AccountBillingGateway(IAccountDbContext accounts) : IBillingAccountGateway
{
    public Task<bool> AccountExistsAsync(Guid accountId, CancellationToken cancellationToken) =>
        accounts.Accounts.AsNoTracking().AnyAsync(a => a.Id == accountId, cancellationToken);

    public void RecordBillingCustomerCreated(Guid accountId, DateTimeOffset at) =>
        accounts.AccountAdminChanges.Add(AccountAdminChange.Record(
            accountId, AccountAdminChangeKinds.BillingCustomerCreated, null, "A payment customer was created for this account.", at));
}
