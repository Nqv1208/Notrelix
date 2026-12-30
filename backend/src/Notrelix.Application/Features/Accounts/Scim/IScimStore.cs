namespace Notrelix.Application.Features.Accounts.Scim;

/// <summary>The directory a bearer token names, as the database derived it.</summary>
public sealed record ScimPrincipal(Guid DirectoryId, Guid AccountId, bool Operating, Guid[] DefaultWorkspaceIds, string DefaultWorkspaceRole);

public sealed record ScimPerson(bool DomainVerified, Guid? UserId, bool UserActive, bool TakenElsewhere);

public sealed record ScimEndResult(string Outcome, Guid[] WorkspaceIds);

/// <summary>
/// The writes a directory may make, each one a database function bound to the Account of the entered scope
/// (062_scim.sql). Nothing here takes an Account id: a token can only ever act on its own Account.
/// </summary>
public interface IScimStore
{
    /// <summary>Binds the request's transaction to the directory of the token digest, or null when no live one has it.</summary>
    Task<ScimPrincipal?> EnterAsync(string tokenHash, CancellationToken cancellationToken);
    Task<ScimPerson> FindPersonAsync(string email, CancellationToken cancellationToken);
    Task CreatePersonAsync(Guid userId, string email, string name, string passwordHash, DateTimeOffset now, CancellationToken cancellationToken);
    Task RenamePersonAsync(Guid userId, string name, DateTimeOffset now, CancellationToken cancellationToken);
    /// <summary>"joined", "active" or "denied".</summary>
    Task<string> JoinMemberAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);
    /// <summary>"ended", "none", "last-owner" or "denied".</summary>
    Task<ScimEndResult> EndMemberAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);
    Task<bool> JoinWorkspaceAsync(Guid workspaceId, Guid userId, string role, DateTimeOffset now, CancellationToken cancellationToken);
    Task RecordRunAsync(Guid directoryId, int created, int updated, int disabled, string? error, DateTimeOffset now, CancellationToken cancellationToken);
}
