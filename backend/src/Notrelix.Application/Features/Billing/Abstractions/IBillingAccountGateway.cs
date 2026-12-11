namespace Notrelix.Application.Features.Billing.Abstractions;

/// <summary>
/// What billing needs from the Account context, kept behind a port so Billing never reads Account persistence directly.
/// </summary>
public interface IBillingAccountGateway
{
    Task<bool> AccountExistsAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>Adds the admin-visible audit entry for a new provider customer; saved with the caller's unit of work.</summary>
    void RecordBillingCustomerCreated(Guid accountId, DateTimeOffset at);
}
