namespace Notrelix.Application.Features.Workspaces.Public.Lifecycle;

/// <summary>Workspaces-published fact for Accounts: which live Workspaces belong to an Account (routes link only these).</summary>
public interface IAccountWorkspaceFacts
{
    Task<IReadOnlyList<AccountWorkspaceFact>> ListAsync(Guid accountId, CancellationToken cancellationToken);
}

public sealed record AccountWorkspaceFact(Guid Id, string Name, string Slug, string Status, DateTimeOffset CreatedAt);
