using Notrelix.Application.Features.Billing.Usage;
using Notrelix.Application.Features.Operators.Public.Audit;

namespace Notrelix.Application.Features.Billing.Operator;

/// <summary>
/// The platform operator's repair and correction of metered usage. Both only append to the ledger, need a reason and leave
/// an audit row when they changed something.
/// </summary>
public sealed class OperatorUsageService(
    IOperatorBillingUsage usage, IOperatorAuditTrail audit, IOperatorChangeCommit commit)
{
    public async Task<IReadOnlyList<UsageDifference>> RepairAsync(
        Guid accountId, string? reason, CancellationToken cancellationToken)
    {
        OperatorAuditRecord.EnsureReason(reason);
        return await usage.InTransactionAsync(
            async () =>
            {
                var differences = await usage.RepairAsync(accountId, cancellationToken);
                if (differences.Count > 0)
                {
                    audit.Record(new OperatorAuditRecord(
                        "usage.repair", "account", accountId, accountId, reason!,
                        differences.Select(d => new { d.WorkspaceId, d.Metric, d.PeriodStart, value = d.Stored }),
                        differences.Select(d => new { d.WorkspaceId, d.Metric, d.PeriodStart, value = d.Expected })));
                    await commit.CommitAsync(cancellationToken);
                }

                return differences;
            },
            cancellationToken);
    }

    /// <summary>The operation id is the idempotency key: the database answers a repeat without appending again.</summary>
    public async Task<UsageCorrection> CorrectAsync(
        Guid accountId, Guid executionId, int quantity, string? reason, Guid operationId, CancellationToken cancellationToken)
    {
        OperatorAuditRecord.EnsureReason(reason);
        if (operationId == Guid.Empty || executionId == Guid.Empty || quantity < 0)
            throw new Notrelix.Application.Common.Exceptions.ValidationException(
                "An execution id, a quantity of zero or more and an operation id are required.");

        return await usage.InTransactionAsync(
            async () =>
            {
                var correction = await usage.CorrectAsync(accountId, executionId, quantity, reason!.Trim(), operationId, cancellationToken);
                if (correction.Outcome == "NotFound")
                    throw new NotFoundException("Usage fact", executionId);
                if (correction.Outcome == "OperationUsed")
                    throw new ConflictException("This operation id is already used for another correction.");
                if (correction.Outcome == "Corrected")
                {
                    audit.Record(new OperatorAuditRecord(
                        "usage.correct", "usage_fact", executionId, accountId, reason!,
                        new { quantity = correction.QuantityBefore }, new { quantity = correction.QuantityAfter, operationId }));
                    await commit.CommitAsync(cancellationToken);
                }

                return correction;
            },
            cancellationToken);
    }
}
