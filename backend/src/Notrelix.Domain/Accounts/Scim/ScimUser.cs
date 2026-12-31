namespace Notrelix.Domain.Accounts.Scim;

/// <summary>The directory's view of one person of the Account. It outlives a deactivation and ends with a SCIM delete.</summary>
public class ScimUser : AuditableEntity, IAccountScoped
{
    public const int MaxTextLength = 320;

    public Guid AccountId { get; private set; }
    public Guid UserId { get; private set; }
    public string UserName { get; private set; } = null!;
    public string? ExternalId { get; private set; }
    public string DisplayName { get; private set; } = null!;
    public string? GivenName { get; private set; }
    public string? FamilyName { get; private set; }
    public bool Active { get; private set; }
    /// <summary>Only a person the directory created is renamed by it.</summary>
    public bool CreatedByDirectory { get; private set; }
    public DateTimeOffset ProvisionedAt { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }

    private ScimUser() : base() { }

    public static ScimUser Create(
        Guid accountId, Guid userId, string userName, string? externalId, string displayName,
        string? givenName, string? familyName, bool createdByDirectory, DateTimeOffset now)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(userId);
        Guard.NotNullOrWhiteSpace(userName);

        var user = new ScimUser
        {
            AccountId = accountId,
            UserId = userId,
            UserName = userName,
            CreatedByDirectory = createdByDirectory,
            Active = true,
            ProvisionedAt = now,
        };
        user.Update(externalId, displayName, givenName, familyName, now);
        return user;
    }

    public void Update(string? externalId, string displayName, string? givenName, string? familyName, DateTimeOffset now)
    {
        Guard.NotNullOrWhiteSpace(displayName);
        ExternalId = externalId;
        DisplayName = displayName;
        GivenName = givenName;
        FamilyName = familyName;
        ChangedAt = now;
    }

    public void SetActive(bool active, DateTimeOffset now)
    {
        Active = active;
        ChangedAt = now;
    }
}
