namespace Notrelix.Domain.Accounts.Accounts.Events;

[EventName("accounts.account-legal-name-changed")]
public sealed record AccountLegalNameChangedDomainEvent(
    Guid AccountId,
    string? OldLegalName,
    string? NewLegalName,
    Guid UpdatedBy,
    DateTimeOffset OccurredAt
) : AccountScopedDomainEvent(AccountId, OccurredAt);
