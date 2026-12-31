using Notrelix.Application.Common.Models;

namespace Notrelix.Application.Features.Billing.InvoiceProfiles.Commands.SaveInvoiceProfile;

/// <summary>Saves the buyer details of the account. A stale <c>ExpectedVersion</c> with other values is a conflict.</summary>
public record SaveInvoiceProfileCommand(
    Guid WorkspaceId, string Company, string? TaxId, string AddressLine, string City, string Country, string BillingEmail,
    long ExpectedVersion)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed record SaveInvoiceProfileBody(
    string Company, string? TaxId, string AddressLine, string City, string Country, string BillingEmail, long ExpectedVersion);

public sealed class SaveInvoiceProfileCommandValidator : AbstractValidator<SaveInvoiceProfileCommand>
{
    public SaveInvoiceProfileCommandValidator()
    {
        // The limits are the provider's (a tax id is printed as a 140 character custom field) and the columns'.
        RuleFor(x => x.Company).NotEmpty().MaximumLength(200);
        RuleFor(x => x.TaxId).MaximumLength(50);
        RuleFor(x => x.AddressLine).NotEmpty().MaximumLength(200);
        RuleFor(x => x.City).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Country).NotEmpty().Matches("^\\s*[A-Za-z]{2}\\s*$");
        RuleFor(x => x.BillingEmail).NotEmpty().MaximumLength(254).Matches("^\\s*[^@\\s]+@[^@\\s]+\\.[^@\\s]+\\s*$");
    }
}

public sealed class SaveInvoiceProfileCommandHandler(
    IInvoiceProfileStore store, ICurrentRequestContext requestContext, IDateTimeProvider clock)
    : IRequestHandler<SaveInvoiceProfileCommand, Result>
{
    public async Task<Result> Handle(SaveInvoiceProfileCommand request, CancellationToken cancellationToken)
    {
        var fields = new InvoiceProfileFields(
            request.Company.Trim(),
            string.IsNullOrWhiteSpace(request.TaxId) ? null : request.TaxId.Trim(),
            request.AddressLine.Trim(),
            request.City.Trim(),
            request.Country.Trim().ToUpperInvariant(),
            request.BillingEmail.Trim());
        var saved = await store.SaveAsync(
            requestContext.RequireAccountId(), request.WorkspaceId, requestContext.UserId, fields, request.ExpectedVersion,
            clock.UtcNow, cancellationToken);
        return saved.Outcome == InvoiceProfileSaveOutcome.StaleVersion
            ? Result.Failure(new ApplicationError(
                "billing.invoice-profile.conflict", "The invoice details changed. Reload and try again.", ApplicationErrorType.Conflict))
            : Result.Success();
    }
}
