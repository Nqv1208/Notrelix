namespace Notrelix.Application.Features.Collaboration.Public.Purge;

/// <summary>
/// Collaboration's published purge (UC-COL-F01, F02, Lead decision L25). A purge job that hard-deletes items or
/// pages calls it inside its own transaction for the targets it removes, so their comments, reactions, mentions,
/// attachments, watchers and read states never outlive them. Idempotent: purging a target with nothing left
/// changes nothing. Activity rows and sent notifications stay (L9).
/// </summary>
public interface ICollaborationTargetPurge
{
    /// <returns>The number of Collaboration rows removed or queued for removal.</returns>
    Task<long> PurgeAsync(string resourceKind, IReadOnlyCollection<Guid> resourceIds, DateTimeOffset now, CancellationToken cancellationToken);
}
