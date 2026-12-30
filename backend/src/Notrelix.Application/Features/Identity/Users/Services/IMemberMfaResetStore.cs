namespace Notrelix.Application.Features.Identity.Users.Services;

/// <summary>
/// The one write that reaches another person's second factor. The database decides whether the request's user may
/// reset this member of this workspace and, if so, removes the factors and recovery codes, ends the sessions and
/// writes the activity and operator audit lines, all in the request's transaction.
/// </summary>
public interface IMemberMfaResetStore
{
    /// <summary>False when the database refuses; nothing changed then.</summary>
    Task<bool> ResetAsync(Guid workspaceId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken);
}
