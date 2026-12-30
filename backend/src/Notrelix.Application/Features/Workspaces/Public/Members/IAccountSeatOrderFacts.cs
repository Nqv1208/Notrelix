namespace Notrelix.Application.Features.Workspaces.Public.Members;

/// <summary>Workspaces-published fact for Billing: who takes the Account's seats, in the order they joined.</summary>
public interface IAccountSeatOrderFacts
{
    /// <summary>
    /// One entry per person who takes a seat of the asked kind, earliest first. The id is null for a person the caller
    /// shares no Workspace with. Empty when the caller does not hold <paramref name="workspaceId"/>.
    /// </summary>
    Task<IReadOnlyList<Guid?>> ListAsync(Guid accountId, Guid workspaceId, bool guests, CancellationToken cancellationToken);
}
