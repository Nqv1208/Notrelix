namespace Notrelix.Domain.Billing.Customers;

/// <summary>
/// The buyer details the provider prints on the account's invoices. Written only through the owner-defined
/// <c>ops.save_invoice_profile</c> function. Old invoices keep what they were issued with.
/// </summary>
public sealed class InvoiceProfile : Entity, IAccountScoped
{
    public Guid AccountId { get; private set; }
    public string Company { get; private set; } = null!;
    public string? TaxId { get; private set; }
    public string AddressLine { get; private set; } = null!;
    public string City { get; private set; } = null!;
    /// <summary>ISO 3166-1 alpha-2.</summary>
    public string Country { get; private set; } = null!;
    public string BillingEmail { get; private set; } = null!;
    public long Version { get; private set; }
    /// <summary>The version the provider last acknowledged; null or lower than <see cref="Version"/> means it is still to send.</summary>
    public long? SyncedVersion { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private InvoiceProfile() { }
}
