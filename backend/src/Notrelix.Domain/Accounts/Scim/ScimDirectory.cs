namespace Notrelix.Domain.Accounts.Scim;

public class ScimDirectory : AggregateRoot, IAccountScoped
{
    public Guid AccountId { get; private set; }
    public Guid? IdentityProviderId { get; private set; }
    public string Name { get; private set; } = null!;
    public string? BaseUrl { get; private set; }
    public string? BearerTokenHash { get; private set; }
    public string Status { get; private set; } = "Active";
    public DateTimeOffset? LastSyncAt { get; private set; }
    /// <summary>The workspaces a provisioned person is added to, and the role there (never above Member).</summary>
    public Guid[] DefaultWorkspaceIds { get; private set; } = [];
    public string DefaultWorkspaceRole { get; private set; } = "Member";

    private ScimDirectory() : base() { }

    public static ScimDirectory Create(Guid accountId, string name, Guid? identityProviderId = null, string? baseUrl = null)
    {
        Guard.NotEmpty(accountId);
        Guard.NotNullOrWhiteSpace(name);
        Guard.MaxLength(name, 120);

        return new ScimDirectory
        {
            AccountId = accountId,
            IdentityProviderId = identityProviderId,
            Name = name.Trim(),
            BaseUrl = baseUrl?.Trim()
        };
    }

    public void Enable()
    {
        if (Status == "Active") return;
        Status = "Active";
    }

    public void Disable()
    {
        if (Status == "Disabled") return;
        Status = "Disabled";
    }

    public void MarkError()
    {
        Status = "Error";
    }

    public void RecordSync(DateTimeOffset syncedAt)
    {
        LastSyncAt = syncedAt;
    }

    public void SetWorkspaceDefaults(IEnumerable<Guid> workspaceIds, string role)
    {
        Guard.NotNullOrWhiteSpace(role);
        if (role is not ("Member" or "Viewer"))
            throw new ArgumentException("A directory grants Member or Viewer only.", nameof(role));
        DefaultWorkspaceIds = workspaceIds.Distinct().ToArray();
        DefaultWorkspaceRole = role;
    }

    public void UpdateCredentials(string? bearerTokenHash)
    {
        BearerTokenHash = bearerTokenHash;
    }
}
