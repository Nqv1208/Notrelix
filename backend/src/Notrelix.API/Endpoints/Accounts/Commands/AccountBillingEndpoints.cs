using Notrelix.API.Extensions;
using Notrelix.Application.Features.Billing.Provider.Commands.EnsureBillingCustomer;

namespace Notrelix.API.Endpoints.Accounts.Commands;

public static class AccountBillingEndpoints
{
    public static IEndpointRouteBuilder MapAccountBilling(this IEndpointRouteBuilder group)
    {
        group.MapAccountPost("/billing/customer", EnsureCustomerAsync)
            .WithName("Accounts.EnsureBillingCustomer")
            .WithTags("Accounts")
            .WithSummary("Create the account's payment customer if it does not exist, and return whether it exists (Owner only)")
            .Produces<BillingCustomerStateDto>();
        return group;
    }

    private static async Task<IResult> EnsureCustomerAsync(ISender sender)
    {
        var result = await sender.Send(new EnsureBillingCustomerCommand());
        return result.ToApiResult();
    }
}
