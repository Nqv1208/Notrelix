using Notrelix.Application.Common.Models;

namespace Notrelix.Application.Features.Billing.PaymentMethods.Commands.RemovePaymentMethod;

/// <summary>
/// Removes a card: it is marked Removed (the row stays as history) and detached at the provider. The only card of an account on
/// an active paid plan is refused. When the default is removed the newest remaining card becomes the default, at the provider
/// first, so there is never a moment in which the provider has nothing to charge. When the provider refuses or cannot be
/// reached the local removal is rolled back: the card stays listed and the person can try again. Needs ManageBilling.
/// </summary>
public record RemovePaymentMethodCommand(Guid WorkspaceId, Guid MethodId)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class RemovePaymentMethodCommandHandler(
    IPaymentMethodStore store,
    ProviderDefaultPaymentMethod providerDefault,
    IPaymentMethodProvider provider,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock)
    : IRequestHandler<RemovePaymentMethodCommand, Result>
{
    public async Task<Result> Handle(RemovePaymentMethodCommand request, CancellationToken cancellationToken)
    {
        var accountId = requestContext.RequireAccountId();
        var result = await store.RemoveAsync(
            accountId, request.WorkspaceId, requestContext.UserId, request.MethodId, clock.UtcNow, cancellationToken);

        switch (result.Outcome)
        {
            case PaymentMethodRemoveOutcome.NotFound:
                return Result.Failure(new ApplicationError(
                    "billing.payment-methods.not-found", "This payment method was not found.", ApplicationErrorType.NotFound));
            case PaymentMethodRemoveOutcome.LastPaid:
                return Result.Failure(new ApplicationError(
                    "billing.payment-methods.last-paid",
                    "The only payment method of a paid plan cannot be removed. Add another one first.",
                    ApplicationErrorType.BusinessRule));
        }

        if (result.ProviderMethodId is not { } methodId) return Result.Success();

        if (result.NewDefaultProviderMethodId is { } next) await providerDefault.SetAsync(accountId, next, cancellationToken);
        var detached = await provider.DetachAsync(methodId, cancellationToken);
        if (!detached.Succeeded) throw PaymentMethodMapper.RollBack(detached.ErrorCode!, detached.Retryable);
        return Result.Success();
    }
}
