namespace Notrelix.Application.Features.Billing.Abstractions;

/// <summary>
/// Puts a billing change the platform operator made into the account's own history, in the same unit of work as the change. The
/// operator is named as such, never as a person of the account.
/// </summary>
public interface IOperatorBillingHistory
{
    void Record(Guid accountId, string summary, DateTimeOffset at);

    void RecordInvoiceChange(Guid accountId, string summary, DateTimeOffset at);
}
