using System.Text.Json;
using Notrelix.Application.Features.Operators.Abstractions;
using Notrelix.Application.Features.Operators.Public.Audit;
using Notrelix.Application.Features.Operators.Public.Principal;
using Notrelix.Domain.Operators;

namespace Notrelix.Application.Features.Operators.Audit;

internal sealed class OperatorOperationLedger(IOperatorsDbContext context, ICurrentOperator currentOperator, IDateTimeProvider clock)
    : IOperatorOperationLedger
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<OperatorPriorOperation?> FindAsync(Guid operationId, CancellationToken cancellationToken) =>
        context.OperatorOperations.AsNoTracking()
            .Where(o => o.Id == operationId)
            .Select(o => new OperatorPriorOperation(o.Action, o.Request, o.ResultJson))
            .FirstOrDefaultAsync(cancellationToken);

    public void Record(Guid operationId, string action, string request) => context.OperatorOperations.Add(
        OperatorOperation.Record(operationId, currentOperator.OperatorId, action, request, clock.UtcNow));

    public async Task CompleteAsync(Guid operationId, object result, CancellationToken cancellationToken)
    {
        var operation = await context.OperatorOperations.SingleAsync(o => o.Id == operationId, cancellationToken);
        operation.Complete(JsonSerializer.Serialize(result, Json));
        await context.SaveChangesAsync(cancellationToken);
    }
}
