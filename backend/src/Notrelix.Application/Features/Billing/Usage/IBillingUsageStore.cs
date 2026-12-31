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
