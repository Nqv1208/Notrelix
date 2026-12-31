using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Execution;

namespace Notrelix.Application.Features.Billing.InvoiceProfiles;

public sealed record InvoiceProfileFields(
    string Company, string? TaxId, string AddressLine, string City, string Country, string BillingEmail);

public sealed record StoredInvoiceProfile(InvoiceProfileFields Fields, long Version);

/// <summary><c>Version</c> is 0 and <c>Profile</c> null until the details are first saved.</summary>
public sealed record InvoiceProfileDto(InvoiceProfileFields? Profile, long Version, bool CanManage);

public enum InvoiceProfileSaveOutcome { Saved, Unchanged, StaleVersion }

public sealed record InvoiceProfileSaveResult(InvoiceProfileSaveOutcome Outcome, long Version);

public interface IInvoiceProfileStore
{
    Task<StoredInvoiceProfile?> FindAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>The same values again change nothing, whatever version the caller saw.</summary>
    Task<InvoiceProfileSaveResult> SaveAsync(
        Guid accountId, Guid workspaceId, Guid userId, InvoiceProfileFields fields, long expectedVersion, DateTimeOffset at,
        CancellationToken cancellationToken);
}

public record GetInvoiceProfileQuery(Guid WorkspaceId)
    : IQuery<Result<InvoiceProfileDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class GetInvoiceProfileQueryHandler(
    IInvoiceProfileStore store,
    ICurrentRequestContext requestContext,
    IExecutionContextReader executionContext,
    IRequestDescriptorRegistry descriptors,
    IAccessFactsProvider facts,
    IAccessPolicyEvaluator policy)
    : IRequestHandler<GetInvoiceProfileQuery, Result<InvoiceProfileDto>>
{
    public async Task<Result<InvoiceProfileDto>> Handle(GetInvoiceProfileQuery request, CancellationToken cancellationToken)
    {
        var stored = await store.FindAsync(requestContext.RequireAccountId(), cancellationToken);
        return Result<InvoiceProfileDto>.Success(new InvoiceProfileDto(
            stored?.Fields, stored?.Version ?? 0, await CanManageAsync(request.WorkspaceId, cancellationToken)));
    }

    // The same decision the pipeline gives the save.
    private async Task<bool> CanManageAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var context = executionContext.Snapshot
            ?? throw new SecurityMisconfigurationException("Execution context is not resolved for reading invoice details.");
        var probe = new SaveInvoiceProfileCommand(workspaceId, "", null, "", "", "", "", 0);
        var descriptor = descriptors.GetRequired(typeof(SaveInvoiceProfileCommand));
        var known = await facts.ResolveAsync(descriptor, context, probe, cancellationToken);
        return policy.Evaluate(descriptor, context, known, probe).Kind == AccessDecisionKind.Allowed;
    }
}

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
