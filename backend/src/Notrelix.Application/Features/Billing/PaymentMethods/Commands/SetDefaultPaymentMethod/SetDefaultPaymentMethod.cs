using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;

namespace Notrelix.Application.Features.Billing.PaymentMethods.Commands.SetDefaultPaymentMethod;

/// <summary>
/// Makes one card the account's default: the new one is set and the old one unset in one commit, so exactly one default
/// exists. The same default again changes nothing. A stale <c>ExpectedVersion</c> is a conflict (409); the provider's default
/// is set after the commit, and repeating the request repeats that step.
/// </summary>
public record SetDefaultPaymentMethodCommand(Guid WorkspaceId, Guid MethodId, long? ExpectedVersion)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class SetDefaultPaymentMethodCommandHandler(
    IPaymentMethodStore store,
    IBillingCustomerStore customers,
    IPaymentMethodProvider provider,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock)
    : IRequestHandler<SetDefaultPaymentMethodCommand, Result>
{
    public async Task<Result> Handle(SetDefaultPaymentMethodCommand request, CancellationToken cancellationToken)
    {
        var accountId = requestContext.RequireAccountId();
        var result = await store.SetDefaultAsync(
            accountId, request.WorkspaceId, requestContext.UserId, request.MethodId, request.ExpectedVersion, clock.UtcNow, cancellationToken);

        switch (result.Outcome)
        {
            case PaymentMethodDefaultOutcome.NotFound:
                return Result.Failure(new ApplicationError(
                    "billing.payment-methods.not-found", "This payment method was not found.", ApplicationErrorType.NotFound));
            case PaymentMethodDefaultOutcome.Conflict:
                return Result.Failure(new ApplicationError(
                    "billing.payment-methods.conflict", "The payment methods changed. Reload and try again.", ApplicationErrorType.Conflict));
        }

        var lookup = await customers.FindAsync(accountId, cancellationToken);
        if (lookup.ProviderCustomerId is not { } customerId || result.ProviderMethodId is not { } methodId)
            return Result.Success();

        var made = await provider.SetDefaultAsync(
            new SetProviderDefaultMethod("notrelix-payment-method-default-" + Guid.NewGuid().ToString("N"), customerId, methodId),
            cancellationToken);
        return made.Succeeded
            ? Result.Success()
            : Result.Failure(PaymentMethodMapper.FromProvider(made.ErrorCode!, made.Retryable));
    }
}
