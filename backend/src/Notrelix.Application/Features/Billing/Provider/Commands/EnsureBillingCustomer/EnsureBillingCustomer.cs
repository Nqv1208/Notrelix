using Notrelix.Application.Common.Models;

namespace Notrelix.Application.Features.Billing.Provider.Commands.EnsureBillingCustomer;

/// <summary>The provider-customer state of an account. It carries no provider id: only whether one exists.</summary>
public sealed record BillingCustomerStateDto(Guid AccountId, bool HasProviderCustomer);

/// <summary>
/// Creates the account's provider customer if it does not exist yet, and returns its state. This is the first billing action
/// an account needs before a checkout exists. It is an Account Owner action (ManageAccount is owner-only today; the
/// dedicated billing permission is not in the catalog yet). The request carries no data session, so the provider call
/// runs outside any database transaction.
/// </summary>
public record EnsureBillingCustomerCommand()
    : ICommand<Result<BillingCustomerStateDto>>, INoDataRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccount;
    public ResourceRef? Resource => null;
}

public sealed class EnsureBillingCustomerCommandHandler(
    IBillingCustomerProvisioning provisioning,
    ICurrentRequestContext requestContext)
    : IRequestHandler<EnsureBillingCustomerCommand, Result<BillingCustomerStateDto>>
{
    public async Task<Result<BillingCustomerStateDto>> Handle(EnsureBillingCustomerCommand request, CancellationToken cancellationToken)
    {
        var accountId = requestContext.RequireAccountId();
        await provisioning.EnsureAsync(accountId, cancellationToken);
        return Result<BillingCustomerStateDto>.Success(new BillingCustomerStateDto(accountId, true));
    }
}
