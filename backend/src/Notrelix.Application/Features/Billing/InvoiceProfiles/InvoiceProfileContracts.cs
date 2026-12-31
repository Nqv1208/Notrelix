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
