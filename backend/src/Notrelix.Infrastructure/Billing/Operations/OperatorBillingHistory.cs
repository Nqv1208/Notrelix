using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Billing.Operations;

internal sealed class OperatorBillingHistory(ApplicationDbContext context) : IOperatorBillingHistory
{
    public void Record(Guid accountId, string summary, DateTimeOffset at) =>
        Add(accountId, AccountAdminChangeKinds.BillingSubscriptionChanged, summary, at);

    public void RecordInvoiceChange(Guid accountId, string summary, DateTimeOffset at) =>
        Add(accountId, AccountAdminChangeKinds.BillingInvoiceChanged, summary, at);

    private void Add(Guid accountId, string kind, string summary, DateTimeOffset at) => context.AccountAdminChanges.Add(
        AccountAdminChange.Record(accountId, kind, null, summary, at, AccountAdminChangeSources.Operator));
}
