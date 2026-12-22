namespace Notrelix.Application.Features.Integrations.Public.Notices;

/// <summary>
/// Integrations-published facts a "connection needs authorizing again" notice needs: the connection's name and
/// the person who connected it. Collaboration composes the notice; it never reads Integrations persistence.
/// </summary>
public interface IIntegrationConnectionNoticeFacts
{
    /// <summary>The facts of a connection that is still Expired, or null when it was reauthorized, revoked or deleted.</summary>
    Task<IntegrationConnectionNoticeFact?> FindExpiredAsync(Guid workspaceId, Guid connectionId, CancellationToken cancellationToken);
}

/// <param name="Label">The provider and, when the provider named it, the connected account; plain text.</param>
/// <param name="ConnectedBy">The member who connected it, when known.</param>
public sealed record IntegrationConnectionNoticeFact(string Label, Guid? ConnectedBy);
