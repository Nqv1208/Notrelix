namespace Notrelix.Application.Features.Billing.Usage;

/// <summary>One metered fact: the source operation succeeded and <see cref="OperationId"/> names it.</summary>
public sealed record MeteredUsage(
    Guid AccountId, Guid WorkspaceId, string Metric, int Quantity, Guid OperationId, DateTimeOffset OccurredAt);

/// <summary>
/// A workspace's runs in a month, its members and stored bytes. Id and name are null on the one line for the workspaces
/// the caller does not belong to.
/// </summary>
public sealed record WorkspaceUsage(
    Guid? WorkspaceId, string? Name, int WorkspaceCount, long Used, int MemberCount, long StorageBytes);

public interface IBillingUsageStore
{
    /// <summary>
    /// Appends the fact to the ledger and adds it to its month, once per operation id. False when the same fact was
    /// already there; the same id with another account, workspace, metric or quantity throws.
    /// </summary>
    Task<bool> RecordAsync(MeteredUsage usage, CancellationToken cancellationToken);

    /// <summary>The account's use of a metric in the month that starts at <paramref name="periodStart"/>, split over its workspaces.</summary>
    Task<IReadOnlyList<WorkspaceUsage>> ReadAsync(
        Guid accountId, Guid workspaceId, string metric, DateTimeOffset periodStart, CancellationToken cancellationToken);
}

/// <summary>A total that did not match its source. A month is set for metered usage and null for rule capacity.</summary>
public sealed record UsageDifference(Guid WorkspaceId, string Metric, DateTimeOffset? PeriodStart, decimal Stored, decimal Expected);

/// <summary>
/// What the operator's correction of one accepted fact did: Corrected, Repeated (the same operation again), Unchanged,
/// NotFound or OperationUsed (the operation id belongs to another correction).
/// </summary>
public sealed record UsageCorrection(string Outcome, int QuantityBefore, int QuantityAfter);

/// <summary>The operator's side of metered usage. Every change appends ledger rows; none is changed or removed.</summary>
public interface IOperatorBillingUsage
{
    /// <summary>Runs a change and its audit row in one transaction: either both are stored or neither.</summary>
    Task<T> InTransactionAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken);

    Task<IReadOnlyList<UsageDifference>> RepairAsync(Guid accountId, CancellationToken cancellationToken);

    Task<UsageCorrection> CorrectAsync(
        Guid accountId, Guid factId, int quantity, string reason, Guid operationId, CancellationToken cancellationToken);
}
