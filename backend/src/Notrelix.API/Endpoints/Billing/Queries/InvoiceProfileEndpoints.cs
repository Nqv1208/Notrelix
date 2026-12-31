using Notrelix.API.Extensions;
using Notrelix.Application.Features.Billing.InvoiceProfiles;
using Notrelix.Application.Features.Billing.InvoiceProfiles.Commands.SaveInvoiceProfile;
using Notrelix.Application.Features.Billing.InvoiceProfiles.Queries.GetInvoiceProfile;

namespace Notrelix.API.Endpoints.Billing.Queries;

public static class InvoiceProfileEndpoints
{
    public static IEndpointRouteBuilder MapInvoiceProfile(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/invoice-profile", GetAsync)
            .WithName("Billing.InvoiceProfile.Get")
            .WithTags("Billing")
            .WithSummary("The buyer details printed on the account's invoices")
            .Produces<InvoiceProfileDto>();

        group.MapWorkspacePut("/invoice-profile", SaveAsync)
            .WithName("Billing.InvoiceProfile.Save")
            .WithTags("Billing")
            .WithSummary("Save the buyer details; invoices issued afterwards carry them")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict);

        return group;
    }

    private static async Task<IResult> GetAsync(Guid workspaceId, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetInvoiceProfileQuery(workspaceId), ct)).ToApiResult();

    private static async Task<IResult> SaveAsync(Guid workspaceId, SaveInvoiceProfileBody body, ISender sender, CancellationToken ct) =>
        (await sender.Send(
            new SaveInvoiceProfileCommand(
                workspaceId, body.Company ?? "", body.TaxId, body.AddressLine ?? "", body.City ?? "", body.Country ?? "",
                body.BillingEmail ?? "", body.ExpectedVersion),
            ct)).ToNoContentResult();
}
