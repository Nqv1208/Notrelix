namespace Notrelix.Application.Features.Operators.Public.Audit;

/// <summary>An operator command that was carried out already. <see cref="ResultJson"/> is null when its answer was not stored.</summary>
public sealed record OperatorPriorOperation(string Action, string Request, string? ResultJson);

/// <summary>
/// The operator commands carried out, by their operation id. <see cref="Record"/> is saved by the same commit as the change, so two
/// runs of one id cannot both take effect: the second commit conflicts.
/// </summary>
public interface IOperatorOperationLedger
{
    Task<OperatorPriorOperation?> FindAsync(Guid operationId, CancellationToken cancellationToken);

    void Record(Guid operationId, string action, string request);

    /// <summary>Stores the first answer, after the change is committed.</summary>
    Task CompleteAsync(Guid operationId, object result, CancellationToken cancellationToken);
}
