using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Provider;

namespace Notrelix.Application.Features.Billing.PaymentMethods.Commands.StartPaymentMethodSetup;

/// <summary>
/// Opens the provider's hosted page where a card is entered. The account's provider customer is created first when it has
/// none. Notrelix receives no card data: the person returns to the billing page and the setup is confirmed from there.
/// Needs ManageBilling. The hosted address goes to the person who asked and is stored nowhere, not even as an idempotency
/// answer another person could replay: a repeat simply gets a new page, and a page nobody finishes leaves nothing behind.
/// </summary>
public record StartPaymentMethodSetupCommand(Guid WorkspaceId)
    : ICommand<Result<PaymentMethodSetupDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class StartPaymentMethodSetupCommandHandler(
    IBillingCustomerProvisioning customers,
    IPaymentMethodProvider provider,
    ICurrentRequestContext requestContext)
    : IRequestHandler<StartPaymentMethodSetupCommand, Result<PaymentMethodSetupDto>>
{
    public async Task<Result<PaymentMethodSetupDto>> Handle(StartPaymentMethodSetupCommand request, CancellationToken cancellationToken)
    {
        var accountId = requestContext.RequireAccountId();
        BillingCustomerRef customer;
        try
        {
            customer = await customers.EnsureAsync(accountId, cancellationToken);
        }
        catch (BillingProviderException ex)
        {
            return Result<PaymentMethodSetupDto>.Failure(PaymentMethodMapper.FromProvider(ex.Code, ex.Retryable));
        }

        var created = await provider.CreateSetupSessionAsync(
            new CreateProviderSetupSession(
                "notrelix-payment-method-setup-" + Guid.NewGuid().ToString("N"), accountId, customer.ProviderCustomerId,
                $"/workspaces/{request.WorkspaceId:D}/billing"),
            cancellationToken);
        return created.Succeeded
            ? Result<PaymentMethodSetupDto>.Success(new PaymentMethodSetupDto(created.Value!.Url))
            : Result<PaymentMethodSetupDto>.Failure(PaymentMethodMapper.FromProvider(created.ErrorCode!, created.Retryable));
    }
}
