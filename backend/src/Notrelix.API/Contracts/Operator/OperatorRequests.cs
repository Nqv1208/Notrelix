namespace Notrelix.API.Contracts.Operator;

public sealed record OperatorSignInRequest(string? Email, string? Password);

public sealed record OperatorReasonRequest(string? Reason, long ExpectedVersion);

/// <summary>A dead letter has no version: the conditional update decides who wins, so the request carries the reason only.</summary>
public sealed record OperatorDeadLetterReasonRequest(string? Reason);

public sealed record OperatorChangePlanRequest(Guid PlanId, string? Reason, long? ExpectedVersion, Guid OperationId);

public sealed record OperatorAccountPlansRequest(IReadOnlyList<Guid> AccountIds);

public sealed record OperatorPlanLimitRequest(string FeatureCode, bool IsUnlimited, int Limit);

public sealed record OperatorPlanRevisionRequest(
    string FamilyKey, int Revision, string Name, string Tier, decimal PriceAmount, string Currency, string Period,
    IReadOnlyList<OperatorPlanLimitRequest>? Limits, string? Reason);

public sealed record OperatorGrantOverrideRequest(
    string FeatureCode, bool IsUnlimited, int Limit, DateTimeOffset? ExpiresAt, string? Reason);

public sealed record OperatorVoidInvoiceRequest(string? Reason, long ExpectedVersion, Guid OperationId);

public sealed record OperatorCreditInvoiceRequest(decimal Amount, string? Reason, long ExpectedVersion, Guid OperationId);

public sealed record OperatorRepairUsageRequest(string? Reason);

public sealed record OperatorCorrectUsageRequest(Guid ExecutionId, int Quantity, string? Reason, Guid OperationId);
