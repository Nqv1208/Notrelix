using Notrelix.Application.Common.Models;

namespace Notrelix.Application.Features.Billing.PaymentMethods.Commands.RemovePaymentMethod;

/// <summary>
/// Removes a card: it is marked Removed (the row stays as history) and detached at the provider. The only card of an account on
/// an active paid plan is refused. When the default is removed the newest remaining card becomes the default. Repeating the
/// request repeats the detach, so a detach that failed can be retried.
/// </summary>
public record RemovePaymentMethodCommand(Guid WorkspaceId, Guid MethodId)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class RemovePaymentMethodCommandHandler(
    IPaymentMethodStore store,
    Abstractions.IBillingCustomerStore customers,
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

        var detached = await provider.DetachAsync(
            new DetachProviderMethod("notrelix-payment-method-detach-" + methodId, methodId), cancellationToken);
        if (!detached.Succeeded)
            return Result.Failure(PaymentMethodMapper.FromProvider(detached.ErrorCode!, detached.Retryable));

        if (result.NewDefaultProviderMethodId is { } next
            && (await customers.FindAsync(accountId, cancellationToken)).ProviderCustomerId is { } customerId)
        {
            var made = await provider.SetDefaultAsync(
                new SetProviderDefaultMethod("notrelix-payment-method-default-" + Guid.NewGuid().ToString("N"), customerId, next),
                cancellationToken);
            if (!made.Succeeded) return Result.Failure(PaymentMethodMapper.FromProvider(made.ErrorCode!, made.Retryable));
        }

        return Result.Success();
    }
}
