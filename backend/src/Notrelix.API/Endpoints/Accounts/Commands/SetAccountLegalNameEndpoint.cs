using Notrelix.API.Contracts.Accounts.Requests;
using Notrelix.API.Extensions;
using Notrelix.Application.Features.Accounts.Accounts.Commands.SetAccountLegalName;

namespace Notrelix.API.Endpoints.Accounts.Commands;

public static class SetAccountLegalNameEndpoint
{
    public static IEndpointRouteBuilder MapSetAccountLegalName(this IEndpointRouteBuilder group)
    {
        group.MapAccountPut("/legal-name", HandleAsync)
            .WithName("Accounts.SetLegalName")
            .WithTags("Accounts")
            .WithSummary("Set or clear the legal name of the current account");
        return group;
    }

    private static async Task<IResult> HandleAsync(
        SetAccountLegalNameRequest request,
        ICurrentRequestContext requestContext,
        ISender sender)
    {
        var result = await sender.Send(new SetAccountLegalNameCommand(
            requestContext.RequireAccountId(), request.LegalName, request.ExpectedVersion));
        return result.ToNoContentResult();
    }
}
