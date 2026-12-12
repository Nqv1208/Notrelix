namespace Notrelix.Domain.Billing.Sales;

/// <summary>
/// A billing manager's request to talk to sales about a contract-priced plan. It is written only through the owner-defined
/// <c>ops.record_sales_request</c> function (the application login has no INSERT on the table) and is never edited: a later
/// request is a new row.
/// </summary>
public sealed class SalesRequest : Entity, IAccountScoped
{
    public Guid AccountId { get; private set; }
    /// <summary>The workspace the person asked from. The request belongs to the account, so it is not workspace-scoped.</summary>
    public Guid OriginWorkspaceId { get; private set; }
    public Guid RequestedBy { get; private set; }

    /// <summary>The plan family the request is about (enterprise today).</summary>
    public string PlanFamily { get; private set; } = null!;

    public DateTimeOffset RequestedAt { get; private set; }

    private SalesRequest() { }

    public static SalesRequest Create(Guid accountId, Guid workspaceId, Guid requestedBy, string planFamily, DateTimeOffset requestedAt)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(workspaceId);
        Guard.NotEmpty(requestedBy);
        Guard.NotNullOrWhiteSpace(planFamily);
        return new SalesRequest
        {
            AccountId = accountId,
            OriginWorkspaceId = workspaceId,
            RequestedBy = requestedBy,
            PlanFamily = planFamily.Trim().ToLowerInvariant(),
            RequestedAt = requestedAt
        };
    }
}
