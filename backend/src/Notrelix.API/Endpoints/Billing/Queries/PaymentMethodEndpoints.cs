using Notrelix.API.Extensions;
using Notrelix.Application.Features.Billing.PaymentMethods;
using Notrelix.Application.Features.Billing.PaymentMethods.Commands.ConfirmPaymentMethodSetup;
using Notrelix.Application.Features.Billing.PaymentMethods.Commands.RemovePaymentMethod;
using Notrelix.Application.Features.Billing.PaymentMethods.Commands.SetDefaultPaymentMethod;
using Notrelix.Application.Features.Billing.PaymentMethods.Commands.StartPaymentMethodSetup;
using Notrelix.Application.Features.Billing.PaymentMethods.Queries.ListPaymentMethods;

namespace Notrelix.API.Endpoints.Billing.Queries;

/// <summary>
/// The account's payment methods. A card is entered only on the provider's hosted page: the add flow returns its address and
/// the return is confirmed from the billing page, so no card data ever reaches these routes.
/// </summary>
public static class PaymentMethodEndpoints
{
    public static IEndpointRouteBuilder MapPaymentMethods(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/payment-methods", ListAsync)
            .WithName("Billing.PaymentMethods.List")
            .WithTags("Billing")
            .WithSummary("List the cards the account has on file, default first, with any warning about them")
            .Produces<PaymentMethodsDto>();

        group.MapWorkspacePost("/payment-methods/setups", StartSetupAsync)
            .WithName("Billing.PaymentMethods.StartSetup")
            .WithTags("Billing")
            .WithSummary("Get the provider's hosted page where a card is entered; the address goes to the caller only and is not stored")
            .Produces<PaymentMethodSetupDto>()
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status429TooManyRequests);

        group.MapWorkspacePost("/payment-methods/setups/confirm", ConfirmSetupAsync)
            .WithName("Billing.PaymentMethods.ConfirmSetup")
            .WithTags("Billing")
            .WithSummary("Record the card of a finished hosted setup; only the brand, last four digits and expiry are kept")
            .Produces<PaymentMethodsDto>()
            .ProducesProblems(StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status429TooManyRequests);

        group.MapWorkspacePut("/payment-methods/{methodId:guid}/default", SetDefaultAsync)
            .WithName("Billing.PaymentMethods.SetDefault")
            .WithTags("Billing")
            .WithSummary("Make one card the account's default; the same default again changes nothing")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblems(StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status429TooManyRequests);

        group.MapWorkspaceDelete("/payment-methods/{methodId:guid}", RemoveAsync)
            .WithName("Billing.PaymentMethods.Remove")
            .WithTags("Billing")
            .WithSummary("Remove a card; the only card of an account on a paid plan is refused")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status429TooManyRequests);

        return group;
    }

    private static async Task<IResult> ListAsync(Guid workspaceId, ISender sender) =>
        (await sender.Send(new ListPaymentMethodsQuery(workspaceId))).ToApiResult();

    private static async Task<IResult> StartSetupAsync(Guid workspaceId, ISender sender) =>
        (await sender.Send(new StartPaymentMethodSetupCommand(workspaceId))).ToApiResult();

    private static async Task<IResult> ConfirmSetupAsync(Guid workspaceId, ConfirmPaymentMethodSetupBody body, ISender sender) =>
        (await sender.Send(new ConfirmPaymentMethodSetupCommand(workspaceId, body.SetupId ?? string.Empty))).ToApiResult();

    private static async Task<IResult> SetDefaultAsync(
        Guid workspaceId, Guid methodId, SetDefaultPaymentMethodBody? body, ISender sender) =>
        (await sender.Send(new SetDefaultPaymentMethodCommand(workspaceId, methodId, body?.ExpectedVersion))).ToNoContentResult();

    private static async Task<IResult> RemoveAsync(Guid workspaceId, Guid methodId, ISender sender) =>
        (await sender.Send(new RemovePaymentMethodCommand(workspaceId, methodId))).ToNoContentResult();
}
