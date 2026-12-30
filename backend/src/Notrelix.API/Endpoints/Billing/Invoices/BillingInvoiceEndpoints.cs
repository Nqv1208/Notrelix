using Notrelix.API.Extensions;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Invoices;
using Notrelix.Application.Features.Billing.Invoices.Commands.PayInvoice;
using Notrelix.Application.Features.Billing.Invoices.Commands.RequestInvoiceDocument;
using Notrelix.Application.Features.Billing.Invoices.Queries.GetInvoice;
using Notrelix.Application.Features.Billing.Invoices.Queries.ListInvoices;
using Notrelix.Application.Features.Billing.Operations;

namespace Notrelix.API.Endpoints.Billing.Invoices;

public static class BillingInvoiceEndpoints
{
    public static IEndpointRouteBuilder MapBillingInvoices(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/invoices", ListAsync)
            .WithName("Billing.Invoice.List")
            .WithTags("Billing")
            .WithSummary("The issued invoices of the account, newest first")
            .WithDescription("Default 50 and at most 200 a page. Pass nextCursor back as cursor for the next page.")
            .Produces<CursorPage<InvoiceListItemDto>>();

        group.MapWorkspaceGet("/invoices/{invoiceId:guid}", GetAsync)
            .WithName("Billing.Invoice.Get")
            .WithTags("Billing")
            .WithSummary("One invoice of the account as it was issued, with its lines")
            .Produces<InvoiceDetailDto>();

        group.MapWorkspacePost("/invoices/{invoiceId:guid}/payments", PayAsync)
            .WithName("Billing.Invoice.Pay")
            .WithTags("Billing")
            .WithSummary("Accept one payment attempt of an open invoice and return the operation to poll; the invoice is paid when the provider reports it")
            .Produces<BillingOperationDto>();

        group.MapWorkspacePost("/invoices/{invoiceId:guid}/document", RequestDocumentAsync)
            .WithName("Billing.Invoice.RequestDocument")
            .WithTags("Billing")
            .WithSummary("Ask for a short-lived link to the document of an invoice and return the operation to poll")
            .Produces<BillingOperationDto>();
        return group;
    }

    private static async Task<IResult> ListAsync(Guid workspaceId, string? cursor, int? limit, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListInvoicesQuery(workspaceId, cursor, limit), ct)).ToApiResult();

    private static async Task<IResult> GetAsync(Guid workspaceId, Guid invoiceId, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetInvoiceQuery(workspaceId, invoiceId), ct)).ToApiResult();

    private static async Task<IResult> PayAsync(Guid workspaceId, Guid invoiceId, PayInvoiceBody body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new PayInvoiceCommand(workspaceId, invoiceId, body.OperationId), ct)).ToApiResult();

    private static async Task<IResult> RequestDocumentAsync(
        Guid workspaceId, Guid invoiceId, RequestInvoiceDocumentBody body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new RequestInvoiceDocumentCommand(workspaceId, invoiceId, body.OperationId), ct)).ToApiResult();
}
