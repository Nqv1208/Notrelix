using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Plans;

namespace Notrelix.Application.Features.Billing.Trials.Commands.StartBillingTrial;

/// <summary>The trial the account now has. <see cref="AlreadyStarted"/> is true when an earlier identical request did it.</summary>
public sealed record BillingTrialDto(string PlanCode, string PlanName, DateTimeOffset TrialEndsAt, bool AlreadyStarted);

public sealed record StartBillingTrialBody(string? PlanCode);

/// <summary>
/// Starts the trial of a paid plan for the account: the subscription becomes Trialing on that plan for 14 days and the plan's
/// limits apply. Only who may read billing may start it (the Owner, or a role the Owner gave that right); no manage-billing
/// permission exists before delegated managers. One trial per account per plan family; a repeat of the same request returns the
/// running trial.
/// </summary>
[IdempotencyOperation("billing.trial.start.v1")]
public record StartBillingTrialCommand(Guid WorkspaceId, string? PlanCode)
    : ICommand<Result<BillingTrialDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IIdempotentRequest
{
    public PermissionAction Action => PermissionAction.ManageBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class StartBillingTrialCommandHandler(
    BillingPlanCatalogReader catalog,
    IBillingTrialStore store,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock)
    : IRequestHandler<StartBillingTrialCommand, Result<BillingTrialDto>>
{
    public async Task<Result<BillingTrialDto>> Handle(StartBillingTrialCommand request, CancellationToken cancellationToken)
    {
        var code = request.PlanCode?.Trim().ToLowerInvariant();
        var plan = (await catalog.ListSellableAsync(cancellationToken)).FirstOrDefault(p => p.Code == code);
        if (plan is null || !BillingTrialPolicy.IsTrialable(plan))
            return Result<BillingTrialDto>.Failure(new ApplicationError(
                "billing.trial.not-available", "This plan has no trial.", ApplicationErrorType.Validation, "planCode"));

        var result = await store.StartAsync(
            requestContext.RequireAccountId(), request.WorkspaceId, requestContext.UserId, plan.PlanId, plan.Code,
            BillingTrialPolicy.TrialDays, clock.UtcNow, cancellationToken);

        return result.Outcome switch
        {
            BillingTrialStartOutcome.Started or BillingTrialStartOutcome.AlreadyTrialing when result.TrialEndsAt is { } ends =>
                Result<BillingTrialDto>.Success(new BillingTrialDto(
                    plan.Code, plan.Name, ends, result.Outcome == BillingTrialStartOutcome.AlreadyTrialing)),
            BillingTrialStartOutcome.TrialUsed => Result<BillingTrialDto>.Failure(new ApplicationError(
                "billing.trial.already-used", "This account has already had its trial of this plan.", ApplicationErrorType.Conflict)),
            _ => Result<BillingTrialDto>.Failure(new ApplicationError(
                "billing.trial.not-eligible", "A trial can start only from the Free plan.", ApplicationErrorType.Conflict)),
        };
    }
}
