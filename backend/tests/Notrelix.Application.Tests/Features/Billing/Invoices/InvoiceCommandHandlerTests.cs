using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Invoices.Commands.PayInvoice;
using Notrelix.Application.Features.Billing.Invoices.Commands.RequestInvoiceDocument;
using Notrelix.Application.Features.Billing.Invoices.Queries.GetInvoice;
using Notrelix.Application.Features.Billing.Invoices.Queries.ListInvoices;
using Notrelix.Domain.Billing.Operations;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Billing.Invoices;

/// <summary>Paying an invoice and asking for its document only store an operation; the reads are proven on the real database roles.</summary>
public class InvoiceCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();
    private static readonly Guid InvoiceId = Guid.CreateVersion7();
    private static readonly Guid OperationId = Guid.CreateVersion7();

    private readonly Mock<IBillingInvoiceOperationStore> _store = new();
    private readonly Mock<ICurrentRequestContext> _requestContext = new();
    private readonly Mock<IDateTimeProvider> _clock = new();

    public InvoiceCommandHandlerTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(Now);
        _requestContext.Setup(c => c.RequireAccountId()).Returns(AccountId);
        _requestContext.Setup(c => c.UserId).Returns(UserId);
    }

    private void Records(BillingOperationKind kind, BillingOperationRequestOutcome outcome, Guid? stored = null, BillingOperationStatus status = BillingOperationStatus.Pending) =>
        _store.Setup(s => s.RecordAsync(AccountId, WorkspaceId, UserId, OperationId, kind, InvoiceId, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecordedInvoiceOperation(outcome, stored ?? OperationId, status));

    private PayInvoiceCommandHandler Pay() => new(_store.Object, _requestContext.Object, _clock.Object);

    private RequestInvoiceDocumentCommandHandler Document() => new(_store.Object, _requestContext.Object, _clock.Object);

    [Fact]
    public async Task An_accepted_payment_is_pending_and_never_says_paid()
    {
        Records(BillingOperationKind.InvoicePayment, BillingOperationRequestOutcome.Accepted);

        var result = await Pay().Handle(new PayInvoiceCommand(WorkspaceId, InvoiceId, OperationId), CancellationToken.None);

        result.Data.Should().Be(new Application.Features.Billing.Operations.BillingOperationDto(
            OperationId, "InvoicePayment", "Pending", null, null, null));
    }

    [Fact]
    public async Task A_second_click_gets_the_attempt_that_is_already_there()
    {
        var first = Guid.CreateVersion7();
        Records(BillingOperationKind.InvoicePayment, BillingOperationRequestOutcome.Existing, first, BillingOperationStatus.Succeeded);

        var result = await Pay().Handle(new PayInvoiceCommand(WorkspaceId, InvoiceId, OperationId), CancellationToken.None);

        result.Data!.Id.Should().Be(first);
        result.Data.Status.Should().Be("Succeeded");
    }

    [Theory]
    [InlineData(BillingOperationRequestOutcome.IdConflict, "billing.operation.id-conflict", ApplicationErrorType.Conflict)]
    [InlineData(BillingOperationRequestOutcome.InvoiceNotFound, "billing.invoice.not-found", ApplicationErrorType.NotFound)]
    [InlineData(BillingOperationRequestOutcome.InvoiceNotPayable, "billing.invoice.not-payable", ApplicationErrorType.Conflict)]
    public async Task A_refused_payment_carries_a_stable_error(BillingOperationRequestOutcome outcome, string code, ApplicationErrorType type)
    {
        Records(BillingOperationKind.InvoicePayment, outcome);

        var result = await Pay().Handle(new PayInvoiceCommand(WorkspaceId, InvoiceId, OperationId), CancellationToken.None);

        result.TypedErrors[0].Code.Should().Be(code);
        result.TypedErrors[0].Type.Should().Be(type);
    }

    [Fact]
    public async Task A_document_request_is_an_operation_of_its_own_kind()
    {
        Records(BillingOperationKind.InvoiceDocument, BillingOperationRequestOutcome.Accepted);

        var result = await Document().Handle(new RequestInvoiceDocumentCommand(WorkspaceId, InvoiceId, OperationId), CancellationToken.None);

        result.Data!.Kind.Should().Be("InvoiceDocument");
        result.Data.Url.Should().BeNull();
    }

    [Fact]
    public async Task An_empty_operation_id_is_refused_before_the_store()
    {
        var pay = await Pay().Handle(new PayInvoiceCommand(WorkspaceId, InvoiceId, Guid.Empty), CancellationToken.None);
        var document = await Document().Handle(new RequestInvoiceDocumentCommand(WorkspaceId, InvoiceId, Guid.Empty), CancellationToken.None);

        pay.TypedErrors[0].Code.Should().Be("billing.operation.invalid");
        document.TypedErrors[0].Code.Should().Be("billing.operation.invalid");
        _store.VerifyNoOtherCalls();
    }

    [Fact]
    public void Paying_needs_manage_billing_and_every_read_needs_view_billing()
    {
        new PayInvoiceCommand(WorkspaceId, InvoiceId, OperationId).Action.Should().Be(PermissionAction.ManageBilling);
        new RequestInvoiceDocumentCommand(WorkspaceId, InvoiceId, OperationId).Action.Should().Be(PermissionAction.ViewBilling);
        new ListInvoicesQuery(WorkspaceId).Action.Should().Be(PermissionAction.ViewBilling);
        new GetInvoiceQuery(WorkspaceId, InvoiceId).Action.Should().Be(PermissionAction.ViewBilling);
    }
}
