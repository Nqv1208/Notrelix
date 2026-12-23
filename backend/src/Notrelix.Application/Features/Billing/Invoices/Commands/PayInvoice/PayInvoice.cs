using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Operations;
using Notrelix.Domain.Billing.Operations;

namespace Notrelix.Application.Features.Billing.Invoices.Commands.PayInvoice;

/// <summary>
/// Accepts one payment attempt of an open invoice with the method on file and returns the operation to poll. The operation id is
/// chosen by the caller and is the idempotency key: a repeat, or a second click while an attempt has no known result, returns the
/// same operation and makes no second attempt. A worker asks the provider later, outside the request; the invoice is paid only when
/// the provider reports the settlement, never from this answer. An invoice of another account is not found.
/// </summary>
public sealed record PayInvoiceCommand(Guid WorkspaceId, Guid InvoiceId, Guid OperationId)
    : ICommand<Result<BillingOperationDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed record PayInvoiceBody(Guid OperationId);

public sealed class PayInvoiceCommandHandler(
    IBillingInvoiceOperationStore store,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock)
    : IRequestHandler<PayInvoiceCommand, Result<BillingOperationDto>>
{
    public async Task<Result<BillingOperationDto>> Handle(PayInvoiceCommand request, CancellationToken cancellationToken)
    {
        if (request.OperationId == Guid.Empty)
            return Result<BillingOperationDto>.Failure(new ApplicationError(
                "billing.operation.invalid", "An operation id is required.", ApplicationErrorType.Validation));

        var stored = await store.RecordAsync(
            requestContext.RequireAccountId(), request.WorkspaceId, requestContext.UserId, request.OperationId,
            BillingOperationKind.InvoicePayment, request.InvoiceId, clock.UtcNow, cancellationToken);

        return stored.Outcome is BillingOperationRequestOutcome.Accepted or BillingOperationRequestOutcome.Existing
            ? Result<BillingOperationDto>.Success(BillingOperationDto.Pending(stored.OperationId, BillingOperationKind.InvoicePayment, stored.Status))
            : BillingOperationDto.Rejected(stored.Outcome);
    }
}
