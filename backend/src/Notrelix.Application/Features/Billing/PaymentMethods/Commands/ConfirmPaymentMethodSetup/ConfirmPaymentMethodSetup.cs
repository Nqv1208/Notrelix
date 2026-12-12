using System.Text.RegularExpressions;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;

namespace Notrelix.Application.Features.Billing.PaymentMethods.Commands.ConfirmPaymentMethodSetup;

/// <summary>
/// Records the card of a finished hosted setup. The setup is read from the provider (never taken from the request), must
/// belong to this account's provider customer, and must have succeeded; only the provider's reference, the brand, the last four
/// digits and the expiry are kept. The first card of an account becomes its default. Confirming the same setup twice stores
/// one method and answers with the same list.
/// </summary>
[IdempotencyOperation("billing.payment-methods.confirm-setup.v1")]
public record ConfirmPaymentMethodSetupCommand(Guid WorkspaceId, string SetupId)
    : ICommand<Result<PaymentMethodsDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IIdempotentRequest
{
    public PermissionAction Action => PermissionAction.ViewBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed partial class ConfirmPaymentMethodSetupCommandValidator : AbstractValidator<ConfirmPaymentMethodSetupCommand>
{
    public ConfirmPaymentMethodSetupCommandValidator() =>
        RuleFor(c => c.SetupId).NotEmpty().Matches(SetupIdPattern()).WithMessage("The setup id is not valid.");

    [GeneratedRegex("^cs_(test|live)_[A-Za-z0-9]{1,200}$")]
    private static partial Regex SetupIdPattern();
}

public sealed class ConfirmPaymentMethodSetupCommandHandler(
    IBillingCustomerStore customers,
    IPaymentMethodProvider provider,
    IPaymentMethodStore store,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock,
    ILogger<ConfirmPaymentMethodSetupCommandHandler> logger)
    : IRequestHandler<ConfirmPaymentMethodSetupCommand, Result<PaymentMethodsDto>>
{
    public async Task<Result<PaymentMethodsDto>> Handle(ConfirmPaymentMethodSetupCommand request, CancellationToken cancellationToken)
    {
        var accountId = requestContext.RequireAccountId();
        var lookup = await customers.FindAsync(accountId, cancellationToken);
        if (lookup.ProviderCustomerId is not { } customerId)
            return Result<PaymentMethodsDto>.Failure(NotFound());

        var read = await provider.ReadSetupAsync(request.SetupId, cancellationToken);
        if (!read.Succeeded)
            return Result<PaymentMethodsDto>.Failure(PaymentMethodMapper.FromProvider(read.ErrorCode!, read.Retryable));

        var setup = read.Value!;
        // A setup of another account's customer is reported as not found: nothing about it is disclosed.
        if (!string.Equals(setup.CustomerId, customerId, StringComparison.Ordinal))
            return Result<PaymentMethodsDto>.Failure(NotFound());
        if (!setup.Completed || setup.Card is not { } card)
            return Result<PaymentMethodsDto>.Failure(new ApplicationError(
                "billing.payment-methods.setup-incomplete", "The card was not added. Nothing was stored.", ApplicationErrorType.Conflict));

        var now = clock.UtcNow;
        var recorded = await store.RecordAsync(accountId, request.WorkspaceId, requestContext.UserId, card, now, cancellationToken);
        if (recorded is { Created: true, IsDefault: true })
        {
            var made = await provider.SetDefaultAsync(
                new SetProviderDefaultMethod("notrelix-payment-method-default-" + Guid.NewGuid().ToString("N"), customerId, card.MethodId),
                cancellationToken);
            // The card is stored either way; making it the provider's default is repeated by "Set as default".
            if (!made.Succeeded)
                logger.LogWarning("The provider default of a new payment method was not set ({Code})", made.ErrorCode);
        }

        var methods = await store.ListAsync(accountId, request.WorkspaceId, cancellationToken);
        return Result<PaymentMethodsDto>.Success(PaymentMethodMapper.ToDto(methods, now));
    }

    private static ApplicationError NotFound() => new(
        "billing.payment-methods.setup-not-found", "This card setup was not found for the account.", ApplicationErrorType.NotFound);
}
