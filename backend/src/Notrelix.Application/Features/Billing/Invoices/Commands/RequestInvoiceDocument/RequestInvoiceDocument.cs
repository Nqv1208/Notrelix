using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Operations;
using Notrelix.Domain.Billing.Operations;

namespace Notrelix.Application.Features.Billing.Invoices.Commands.RequestInvoiceDocument;

/// <summary>
/// Asks for a fresh link to the document of an issued invoice and returns the operation to poll. The provider produced the document
/// when it issued the invoice; the link is short-lived, is handed only to the person who asked, and every request is audited. An
/// invoice of another account is not found.
/// </summary>
public sealed record RequestInvoiceDocumentCommand(Guid WorkspaceId, Guid InvoiceId, Guid OperationId)
    : ICommand<Result<BillingOperationDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed record RequestInvoiceDocumentBody(Guid OperationId);

public sealed class RequestInvoiceDocumentCommandHandler(
    IBillingInvoiceOperationStore store,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock)
    : IRequestHandler<RequestInvoiceDocumentCommand, Result<BillingOperationDto>>
{
    public async Task<Result<BillingOperationDto>> Handle(RequestInvoiceDocumentCommand request, CancellationToken cancellationToken)
    {
        if (request.OperationId == Guid.Empty)
            return Result<BillingOperationDto>.Failure(new ApplicationError(
                "billing.operation.invalid", "An operation id is required.", ApplicationErrorType.Validation));

        var stored = await store.RecordAsync(
            requestContext.RequireAccountId(), request.WorkspaceId, requestContext.UserId, request.OperationId,
            BillingOperationKind.InvoiceDocument, request.InvoiceId, clock.UtcNow, cancellationToken);

        return stored.Outcome is BillingOperationRequestOutcome.Accepted or BillingOperationRequestOutcome.Existing
            ? Result<BillingOperationDto>.Success(BillingOperationDto.Pending(stored.OperationId, BillingOperationKind.InvoiceDocument, stored.Status))
            : BillingOperationDto.Rejected(stored.Outcome);
    }
}
