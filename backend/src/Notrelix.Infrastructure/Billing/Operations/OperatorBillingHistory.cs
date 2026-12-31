using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Billing.Operations;

internal sealed class OperatorBillingHistory(ApplicationDbContext context) : IOperatorBillingHistory
{
    public void Record(Guid accountId, string summary, DateTimeOffset at) => context.AccountAdminChanges.Add(AccountAdminChange.Record(
        accountId, AccountAdminChangeKinds.BillingSubscriptionChanged, null, summary, at, AccountAdminChangeSources.Operator));
}
